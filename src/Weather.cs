using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using Windows.Devices.Geolocation;
using Windows.Security.Authorization.AppCapabilityAccess;

namespace Relay
{
    internal sealed class WeatherPlace
    {
        internal string Name, Description;
        internal double Latitude, Longitude;
    }

    // All state transitions are on the caller's UI dispatcher. Never persist a
    // reading, an IP response, or device coordinates. Only coarse positions
    // leave this class, including manual choices returned to the settings UI.
    internal static class Weather
    {
        internal static string ShortText = "", Tooltip = "", City = "", Status = "天气已关闭";
        internal static bool Busy;
        static CancellationTokenSource request, lookup;
        static readonly Lazy<HttpClient> Client = new Lazy<HttpClient>(CreateClient);
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly TimeSpan MaxAge = TimeSpan.FromHours(3);
        static Reading last;

        sealed class Reading
        {
            internal DateTime Utc;
            internal bool Stale;
            internal string Key, Text, City, Source, Detail;
        }

        sealed class LocationResult
        {
            public bool success { get; set; }
            public string city { get; set; }
            public string name { get; set; }
            public string country { get; set; }
            public string admin1 { get; set; }
            public string admin2 { get; set; }
            public double? latitude { get; set; }
            public double? longitude { get; set; }
        }
        sealed class Places { public LocationResult[] results { get; set; } }
        sealed class Report { public Conditions current { get; set; } }
        sealed class Conditions
        {
            public double? temperature_2m { get; set; }
            public double? apparent_temperature { get; set; }
            public double? relative_humidity_2m { get; set; }
            public double? wind_speed_10m { get; set; }
            public int? weather_code { get; set; }
        }

        static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip,
                SslProtocols = SslProtocols.Tls12
            };
            var client = new HttpClient(handler) {
                Timeout = TimeSpan.FromSeconds(7), MaxResponseContentBufferSize = 96 * 1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RelayMonitor/1.0");
            client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoStore = true };
            return client;
        }

        static Task<T> Json<T>(string url, CancellationToken token)
        {
            // Framework network startup can synchronously consult the system proxy.
            return Task.Run(() => Download<T>(url, token), token);
        }

        static async Task<T> Download<T>(string url, CancellationToken token)
        {
            using (var response = await Client.Value.GetAsync(url, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var parser = new JavaScriptSerializer { MaxJsonLength = 96 * 1024, RecursionLimit = 12 };
                return parser.Deserialize<T>(body);
            }
        }

        static string Clean(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            return new string(text.Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim();
        }

        static WeatherPlace Place(string name, double? lat, double? lon)
        {
            if (!lat.HasValue || !lon.HasValue ||
                !(Math.Abs(lat.Value) <= 90 && Math.Abs(lon.Value) <= 180)) return null;
            return new WeatherPlace { Name = Clean(name), Description = "",
                Latitude = Math.Round(lat.Value, 1, MidpointRounding.AwayFromZero),
                Longitude = Math.Round(lon.Value, 1, MidpointRounding.AwayFromZero) };
        }

        static string Coordinates(WeatherPlace place)
        {
            return "latitude=" + place.Latitude.ToString("0.0", Invariant) +
                   "&longitude=" + place.Longitude.ToString("0.0", Invariant);
        }

        internal static async Task<List<WeatherPlace>> Search(string query)
        {
            var found = new List<WeatherPlace>();
            var previous = lookup;
            var current = lookup = new CancellationTokenSource();
            try
            {
                if (previous != null) previous.Cancel();
                query = Clean(query);
                if (query.Length < 2) return found;
                string url = "https://geocoding-api.open-meteo.com/v1/search?count=10&language=zh&format=json&name=" +
                             Uri.EscapeDataString(query);
                var data = await Json<Places>(url, current.Token);
                if (lookup != current || data == null || data.results == null) return found;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in data.results)
                {
                    if (item == null) continue;
                    var place = Place(item.name, item.latitude, item.longitude);
                    if (place == null || place.Name.Length == 0 || !seen.Add(place.Name + Coordinates(place))) continue;
                    place.Description = string.Join(" · ", new[] { item.admin2, item.admin1, item.country }
                        .Select(Clean).Where(s => s.Length != 0 && s != place.Name).Distinct());
                    found.Add(place);
                }
            }
            catch (Exception) { }
            finally { if (lookup == current) lookup = null; current.Dispose(); }
            return found;
        }

        static bool Foreground()
        {
            var app = Application.Current;
            return app != null && app.Dispatcher.CheckAccess() && app.MainWindow != null &&
                   app.MainWindow.IsVisible && app.MainWindow.IsActive;
        }

        static async Task<T> WaitForLocation<T>(Windows.Foundation.IAsyncOperation<T> op, CancellationToken token)
        {
            var ready = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(delegate {
                ready.TrySetCanceled();
                try { ((Windows.Foundation.IAsyncInfo)op).Cancel(); } catch (Exception) { }
            }))
            {
                op.Completed = delegate(Windows.Foundation.IAsyncOperation<T> result, Windows.Foundation.AsyncStatus status) {
                    try { ready.TrySetResult(result.GetResults()); }
                    catch (Exception ex) { ready.TrySetException(ex); }
                };
                return await ready.Task;
            }
        }

        static async Task<WeatherPlace> Device(bool explicitAccess, CancellationToken token)
        {
            // CheckAccess never raises a consent prompt. RequestAccessAsync is
            // strictly limited to a foreground action in the settings panel.
            if (explicitAccess && Foreground())
            {
                using (var permission = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    permission.CancelAfter(TimeSpan.FromSeconds(35));
                    var result = await WaitForLocation(Geolocator.RequestAccessAsync(), permission.Token);
                    if (result != GeolocationAccessStatus.Allowed) throw new UnauthorizedAccessException();
                }
            }
            else if (AppCapability.Create("location").CheckAccess() != AppCapabilityAccessStatus.Allowed)
                throw new UnauthorizedAccessException();

            token.ThrowIfCancellationRequested();
            var locator = new Geolocator { DesiredAccuracyInMeters = 10000 };
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                wait.CancelAfter(TimeSpan.FromSeconds(8));
                var position = await WaitForLocation(locator.GetGeopositionAsync(
                    TimeSpan.FromMinutes(15), TimeSpan.FromSeconds(6)), wait.Token);
                wait.Token.ThrowIfCancellationRequested();
                var point = position.Coordinate.Point.Position;
                // Only the local name lookup uses the reported position. Place
                // rounds both coordinates before the weather request is built.
                var name=await Task.Run(()=>WeatherCities.Nearest(point.Latitude,point.Longitude),token);
                return Place(name.Length==0?"地名未识别":name,point.Latitude,point.Longitude);
            }
        }

        static async Task<WeatherPlace> Estimate(CancellationToken token)
        {
            var result = await Json<LocationResult>("https://ipwho.is/?fields=success,city,latitude,longitude&lang=zh-CN", token);
            return result != null && result.success && !string.IsNullOrWhiteSpace(result.city)
                ? Place(result.city, result.latitude, result.longitude) : null;
        }

        static string Summary(int code)
        {
            switch (code)
            {
                case 0: return "晴";
                case 1: return "晴间多云";
                case 2: return "多云";
                case 3: return "阴";
                case 45: return "雾";
                case 48: return "雾凇";
                case 51: case 53: case 55: return "毛毛雨";
                case 56: case 57: case 66: case 67: return "冻雨";
                case 61: return "小雨";
                case 63: return "中雨";
                case 65: return "大雨";
                case 71: return "小雪";
                case 73: return "中雪";
                case 75: return "大雪";
                case 77: return "米雪";
                case 80: case 81: case 82: return "阵雨";
                case 85: case 86: return "阵雪";
                case 95: return "雷雨";
                case 96: case 99: return "雷雨冰雹";
                default: return "气温";
            }
        }

        static string Whole(double value)
        {
            return Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", Invariant);
        }

        static async Task<Reading> Forecast(WeatherPlace place, string source, string key, CancellationToken token)
        {
            string url = "https://api.open-meteo.com/v1/forecast?" + Coordinates(place) +
                "&current=temperature_2m,weather_code,apparent_temperature,relative_humidity_2m,wind_speed_10m" +
                "&temperature_unit=celsius&wind_speed_unit=ms";
            var report = await Json<Report>(url, token);
            var c = report == null ? null : report.current;
            if (c == null || !c.temperature_2m.HasValue || !(Math.Abs(c.temperature_2m.Value) <= 100)) return null;
            var details = new List<string>();
            if (c.apparent_temperature.HasValue && Math.Abs(c.apparent_temperature.Value) <= 130)
                details.Add("体感 " + Whole(c.apparent_temperature.Value) + "°C");
            if (c.relative_humidity_2m >= 0 && c.relative_humidity_2m <= 100)
                details.Add("湿度 " + Whole(c.relative_humidity_2m.Value) + "%");
            if (c.wind_speed_10m >= 0 && c.wind_speed_10m < 200)
                details.Add("风速 " + c.wind_speed_10m.Value.ToString("0.#", Invariant) + " m/s");
            return new Reading { Utc = DateTime.UtcNow, Key = key, City = place.Name, Source = source,
                Text = Summary(c.weather_code ?? -1) + " " + Whole(c.temperature_2m.Value) + "°C",
                Detail = string.Join("  ·  ", details) };
        }

        static void Present(string reason, WeatherPlace location=null, string origin="")
        {
            if (last == null || DateTime.UtcNow - last.Utc > MaxAge)
            {
                last = null;
                ShortText = reason.Length == 0 ? "天气更新中" : "暂无天气";
                City = location==null ? "" : location.Name;
                Status = (origin.Length>0?origin+" · ":"")+(reason.Length == 0 ? "正在获取天气" : reason);
                Tooltip = (City.Length==0?"":City+"\n")+Status;
                return;
            }
            if (reason.Length != 0) last.Stale = true;
            bool stale = last.Stale;
            if (stale && reason.Length == 0) reason = "正在更新";
            City = last.City;
            ShortText = last.Text + (stale ? " *" : "");
            string time = last.Utc.ToLocalTime().ToString("HH:mm", Invariant);
            Status = stale ? reason + " · " + time + " 读数已过期" : last.Source + " · " + time + " 更新";
            Tooltip = last.City + "  " + last.Text + (last.Detail.Length > 0 ? "\n" + last.Detail : "") +
                      "\n" + (stale ? last.Source + " · " : "") + Status + "\n天气数据 © Open-Meteo · CC BY 4.0" +
                      (last.Source == "IP 估算" ? "\n城市估算 · IPWhois" : last.Source=="Windows 定位" ? "\n附近城市 · GeoNames 离线匹配" : "");
        }

        internal static async Task Refresh(int mode, string city, double latitude, double longitude, bool explicitAccess)
        {
            var prior = request;
            var active = request = new CancellationTokenSource();
            string failure = "天气服务暂不可用";
            WeatherPlace resolved=null;
            string source="";
            try
            {
                if (prior != null) prior.Cancel();
                if (mode < 1 || mode > 3)
                {
                    if (lookup != null) lookup.Cancel();
                    last = null;
                    City = ShortText = Tooltip = "";
                    Status = "天气已关闭";
                    return;
                }
                Busy = true;
                var place = mode == 3 ? Place(city, latitude, longitude) : null;
                string key = mode.ToString(Invariant) + (place == null ? "" : place.Name + Coordinates(place));
                if (last != null && (mode==3 ? last.Key!=key : !last.Key.StartsWith(key+"|",StringComparison.Ordinal))) last = null;
                Present("");
                Status = "正在更新天气";
                source = "手动城市";
                if (mode == 3 && (place == null || place.Name.Length == 0)) { Present("请选择城市"); return; }
                if (mode < 3)
                {
                    failure = "Windows 定位不可用";
                    source = "Windows 定位";
                    try { place = await Device(explicitAccess, active.Token); }
                    catch (UnauthorizedAccessException) { failure = "Windows 定位未授权"; }
                    catch (Exception) { }
                    if (request != active) return;
                    if (place == null && mode == 2)
                    {
                        source = "IP 估算";
                        failure = "定位及 IP 估算不可用";
                        place = await Estimate(active.Token);
                        if (request != active) return;
                    }
                    if (place == null) { Present(failure); return; }
                }
                resolved=place;
                if(mode!=3){
                    // A recent reading is reusable only at the same weather
                    // grid point and with the same displayed city and source.
                    key+="|"+source+"|"+place.Name+"|"+Coordinates(place);
                    if(last!=null&&last.Key!=key)last=null;
                }
                if(last==null)Present("",place,source);
                failure = "天气服务暂不可用";
                var result = await Forecast(place, source, key, active.Token);
                if (request != active) return;
                if (result != null) last = result;
                Present(result == null ? failure : "",place,source);
            }
            catch (Exception) { if (request == active) Present(failure,resolved,resolved==null?"":source); }
            finally
            {
                if (request == active) { request = null; Busy = false; }
                active.Dispose();
            }
        }
    }
}
