using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Relay
{
    internal static class CloudLyrics
    {
        internal sealed class Result
        {
            internal LyricTrack Track;
            internal long DurationMs;
        }

        const string Origin = "https://music.163.com/";
        const int Limit = 1024 * 1024;
        static readonly Lazy<HttpClient> Client = new Lazy<HttpClient>(CreateClient);

        sealed class Search { public int code { get; set; } public Matches result { get; set; } }
        sealed class Matches { public Song[] songs { get; set; } }
        sealed class Singer { public string name { get; set; } }
        sealed class Song
        {
            public string name { get; set; }
            public long id { get; set; }
            public long duration { get; set; }
            public Singer[] artists { get; set; }
        }
        sealed class TextData { public string lyric { get; set; } }
        sealed class Lyrics
        {
            public int code { get; set; }
            public bool nolyric { get; set; }
            public bool uncollected { get; set; }
            public TextData lrc { get; set; }
            public TextData tlyric { get; set; }
            public TextData yrc { get; set; }
        }

        static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                SslProtocols = SslProtocols.Tls12, AutomaticDecompression = DecompressionMethods.GZip
            };
            var http = new HttpClient(handler) {
                Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = Limit
            };
            http.DefaultRequestHeaders.Referrer = new Uri(Origin);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) RELAY/1.0");
            http.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoStore = true };
            return http;
        }

        static async Task<T> Get<T>(string endpoint, CancellationToken token)
        {
            using (var response = await Client.Value.GetAsync(Origin + endpoint, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return new JavaScriptSerializer { RecursionLimit = 24, MaxJsonLength = Limit }.Deserialize<T>(json);
            }
        }

        static string Key(string s)
        {
            return Regex.Replace(s.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), @"[^\p{L}\p{N}]+", "");
        }

        static string BaseTitle(string title)
        {
            var s = title.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            return Key(Regex.Replace(s, @"\([^()]*\)|【[^】]*】|\[[^\]]*\]", ""));
        }

        static bool DifferentVersion(string a, string b)
        {
            foreach (string marker in new[] { "live", "remix", "cover", "instrumental", "acoustic", "demo",
                "remaster", "edit", "version", "spedup", "现场", "翻唱", "伴奏", "混音", "纯音乐", "加速", "降调" })
                if (a.Contains(marker) != b.Contains(marker)) return true;
            return false;
        }

        static int Artists(string artist, Singer[] singers)
        {
            if (artist.Length == 0) return 0;
            if (singers == null || singers.Length == 0) return -1;
            var names = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var singer in singers)
            {
                if (singer == null || String.IsNullOrWhiteSpace(singer.name) || singer.name.Length > 256) continue;
                names.Add(Key(singer.name));
                // NetEase may display a renamed artist as "Name(FormerName)".
                var alias = Regex.Match(singer.name.Normalize(NormalizationForm.FormKC), @"^([^()]+)\(([^()]+)\)$");
                if (alias.Success)
                {
                    names.Add(Key(alias.Groups[1].Value));
                    names.Add(Key(alias.Groups[2].Value));
                }
            }
            if (names.Contains(Key(artist))) return 2;
            int count = 0;
            foreach (var part in Regex.Split(artist.Normalize(NormalizationForm.FormKC).ToLowerInvariant(),
                @"\s+(?:feat(?:uring)?|ft)\.?\s+|[/、,;&|]+"))
            {
                var name = Key(part);
                if (name.Length == 0) continue;
                if (!names.Contains(name)) return -1;
                count++;
            }
            return count == 0 ? -1 : 2 + count;
        }

        static Song Choose(Song[] songs, string title, string artist, long duration)
        {
            if (songs == null) return null;
            string full = Key(title), core = BaseTitle(title);
            Song best = null;
            long highest = -1;
            bool ambiguous = false;
            for (int i = 0; i < Math.Min(8, songs.Length); i++)
            {
                Song s = songs[i];
                if (s == null || s.id <= 0 || String.IsNullOrWhiteSpace(s.name) || s.name.Length > 512) continue;
                string candidate = Key(s.name);
                bool exact = candidate == full;
                if (!exact && (core.Length == 0 || BaseTitle(s.name) != core || DifferentVersion(full, candidate))) continue;
                int artists = Artists(artist, s.artists);
                if (artists < 0) continue;
                bool timed = duration > 0 && s.duration > 0;
                long delta = timed ? Math.Abs(duration - s.duration) : 0;
                if (timed && delta > Math.Min(7000L, Math.Max(3000L, duration / 40))) continue;
                if (artists == 0 && (!exact || !timed || delta > 1500)) continue;
                long score = (exact ? 10000 : 0) + artists * 100 + (timed ? 8000 - delta : 0);
                if (score > highest)
                {
                    ambiguous = artists == 0 && best != null && best.id != s.id && score - highest <= 500;
                    best = s; highest = score;
                }
                else if (artists == 0 && best != null && best.id != s.id && highest - score <= 500) ambiguous = true;
            }
            return ambiguous ? null : best;
        }

        internal static async Task<Result> Find(string title, string artist, long durationMs, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            title = (title ?? "").Trim();
            artist = (artist ?? "").Trim();
            if (title.Length == 0 || title.Length > 256 || artist.Length > 256 || Key(title).Length == 0 ||
                (artist.Length == 0 && durationMs <= 0)) return null;
            string query = Uri.EscapeDataString((title + " " + artist).Trim());
            Search search = await Get<Search>("api/search/get/web?type=1&offset=0&limit=8&s=" + query, token)
                .ConfigureAwait(false);
            if (search == null || search.code != 200) throw new HttpRequestException("网易云音乐搜索暂不可用。");
            var song = Choose(search.result == null ? null : search.result.songs, title, artist, durationMs);
            if (song == null) return null;
            string id = song.id.ToString(CultureInfo.InvariantCulture);
            var data = await Get<Lyrics>("api/song/lyric?id=" + id + "&lv=-1&tv=-1&kv=-1", token)
                .ConfigureAwait(false);
            if (data == null || data.code != 200) throw new HttpRequestException("网易云音乐歌词暂不可用。");
            var result = new Result { DurationMs = Math.Max(0, song.duration) };
            if (data.nolyric || data.uncollected) return result;
            string original = data.lrc == null ? null : data.lrc.lyric;
            string translated = data.tlyric == null ? null : data.tlyric.lyric;
            if (!String.IsNullOrWhiteSpace(original) && original.Contains("纯音乐，请欣赏") &&
                original.Trim().IndexOf('\n') < 0) return result;
            result.Track = LyricTrack.Parse(original, translated);
            if (result.Track == null && data.yrc != null)
                result.Track = LyricTrack.Parse(data.yrc.lyric, translated);
            token.ThrowIfCancellationRequested();
            return result;
        }
    }
}
