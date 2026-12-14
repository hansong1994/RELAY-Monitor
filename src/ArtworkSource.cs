using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Relay
{
    internal static class ArtworkSource
    {
        const string Home = "https://endfield.hypergryph.com/";
        const int MiB = 1024 * 1024;
        static readonly Regex Name = Pattern(@"^(?:kv|key[_-]?visual)(?:[._-]|v?\d)[a-z0-9_.-]*\.(?:jpe?g|png|webp)$");
        static readonly Regex Skip = Pattern(@"(?:^|[-_.])(?:h5|mobile|phone|portrait|vertical|sp|wap|m|thumb(?:nail)?|share|logo|preview|small|blur(?:red)?)(?:[-_.]|$)");
        static readonly Regex Version = Pattern(@"(?:^|[-_.])v?(\d{1,3})[d._-](\d{1,3})(?:[-_.]|$)");
        static readonly Regex Tags = Pattern(@"<(?:link|source|img)\b[^>]{0,4096}>");
        static readonly Regex Attributes = Pattern(@"\b(href|src|rel|as|media)\s*=\s*[""']([^""']{1,2048})[""']");
        static readonly Regex Urls = Pattern(@"\burl\s*\(\s*[""']?([^""'()\s]{1,2048})[""']?\s*\)");
        static readonly Regex Media = Pattern(@"@media\s*([^{]{1,240})\{|\{|\}");
        static readonly Regex Landscape = Pattern(@"orientation\s*:\s*landscape");
        static readonly Regex Portrait = Pattern(@"orientation\s*:\s*portrait");
        static readonly Regex Pc = Pattern(@"(?:^|[-_.])(?:pc|desktop|landscape)(?:[-_.]|$)");
        static readonly Regex PathChars = Pattern(@"^/[a-z0-9/_.-]+$");

        static Regex Pattern(string s)
        {
            return new Regex(s, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        static bool Trusted(Uri u)
        {
            if (u == null || !u.IsAbsoluteUri || u.Scheme != "https" || !u.IsDefaultPort ||
                u.UserInfo.Length != 0 || u.Fragment.Length != 0 || u.AbsoluteUri.Length > 2048 ||
                u.OriginalString.IndexOf('\\') >= 0 || u.AbsolutePath.Contains("//") ||
                u.AbsolutePath.IndexOf('%') >= 0) return false;
            return u.Host == "endfield.hypergryph.com" ||
                   (u.Host == "web.hycdn.cn" && u.AbsolutePath.StartsWith("/endfield/", StringComparison.Ordinal));
        }

        internal static bool IsArtwork(string url)
        {
            Uri u;
            if (String.IsNullOrWhiteSpace(url) || url.Length > 2048 || !Uri.TryCreate(url, UriKind.Absolute, out u) ||
                !Trusted(u) || !PathChars.IsMatch(u.AbsolutePath)) return false;
            string file = u.Segments.Last();
            return Name.IsMatch(file) && !Skip.IsMatch(u.AbsolutePath.Replace('/', '-'));
        }

        static HttpClient Client(int max, int timeout, bool manual)
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                SslProtocols = SslProtocols.Tls12
            };
            var http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(timeout), MaxResponseContentBufferSize = max
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) RelayMonitor/2.2");
            http.DefaultRequestHeaders.Referrer = new Uri(Home);
            if (manual)
            {
                http.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
                {
                    NoCache = true, NoStore = true, MaxAge = TimeSpan.Zero
                };
                http.DefaultRequestHeaders.Pragma.ParseAdd("no-cache");
            }
            return http;
        }

        enum Kind { Page, Style, Image }

        // Validate every redirect before following it. Buffered HTTP has a
        // per-kind size cap and a deadline covering receipt of the payload.
        static byte[] Fetch(HttpClient client, ref Uri url, Kind kind, CancellationToken token)
        {
            for (int hop = 0; hop <= 2; hop++)
            {
                if (!Trusted(url) ||
                    (kind == Kind.Image && !IsArtwork(url.AbsoluteUri)) ||
                    (kind == Kind.Style && !url.AbsolutePath.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) ||
                    (kind == Kind.Page && url.Host != "endfield.hypergryph.com"))
                    throw new InvalidOperationException("已拒绝非官网资源。");
                using (var response = client.GetAsync(url, token).GetAwaiter().GetResult())
                {
                    int code = (int)response.StatusCode;
                    if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                    {
                        Uri location = response.Headers.Location;
                        if (location == null) break;
                        url = new Uri(url, location);
                        continue;
                    }
                    if (code != 200) throw new InvalidOperationException("官网资源暂不可用（" + code + "）。");
                    var ct = response.Content.Headers.ContentType;
                    string type = ct == null ? "" : ct.MediaType.ToLowerInvariant();
                    if ((kind == Kind.Page && type != "text/html" && type != "application/xhtml+xml") ||
                        (kind == Kind.Style && type != "text/css"))
                        throw new InvalidOperationException("官网页面格式已变化。");
                    byte[] data = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                    if (kind == Kind.Image && !ImageBytes(type, data))
                        throw new InvalidOperationException("官网返回的内容不是有效主视觉图片。");
                    return data;
                }
            }
            throw new InvalidOperationException("官网页面跳转异常。");
        }

        static bool ImageBytes(string type, byte[] data)
        {
            if (data.Length < 16 || data.Length > 24 * MiB) return false;
            if (type == "image/jpeg" || type == "image/jpg")
                return data[0] == 255 && data[1] == 216 && data[2] == 255;
            if (type == "image/png")
                return data[0] == 137 && Encoding.ASCII.GetString(data, 1, 7) == "PNG\r\n\u001a\n";
            return type == "image/webp" && Encoding.ASCII.GetString(data, 0, 4) == "RIFF" &&
                   Encoding.ASCII.GetString(data, 8, 4) == "WEBP";
        }

        sealed class Candidate
        {
            internal string Url;
            internal int Layout, Build;
        }

        static void Consider(List<Candidate> choices, Uri origin, string link, string rule)
        {
            Uri u;
            if (Portrait.IsMatch(rule) || !Uri.TryCreate(origin, link, out u) || !IsArtwork(u.AbsoluteUri)) return;
            string file = u.Segments.Last();
            var version = Version.Match(file);
            choices.Add(new Candidate {
                Url = u.AbsoluteUri,
                Layout = Landscape.IsMatch(rule) || Pc.IsMatch(file) ? 2 : 1,
                Build = version.Success ? int.Parse(version.Groups[1].Value) * 1000 + int.Parse(version.Groups[2].Value) : 0
            });
        }

        static void ScanStyle(List<Candidate> choices, Uri origin, string css)
        {
            // Track the enclosing @media block even when nested selectors
            // or multiple screen orientations share the same stylesheet.
            var stack = new Stack<string>();
            stack.Push("");
            Match mark = Media.Match(css);
            foreach (Match match in Urls.Matches(css))
            {
                string link = match.Groups[1].Value;
                if (link.IndexOf("kv", StringComparison.OrdinalIgnoreCase) < 0 &&
                    link.IndexOf("key", StringComparison.OrdinalIgnoreCase) < 0) continue;
                while (mark.Success && mark.Index < match.Index)
                {
                    if (mark.Value == "}") { if (stack.Count > 1) stack.Pop(); }
                    else stack.Push(mark.Groups[1].Success ? mark.Groups[1].Value : stack.Peek());
                    mark = mark.NextMatch();
                }
                Consider(choices, origin, link, stack.Peek());
            }
        }

        internal static string Discover(bool manual)
        {
            try
            {
                var page = new Uri(Home);
                var choices = new List<Candidate>();
                var styles = new List<Uri>();
                string html;
                using (var http = Client(4 * MiB, 16, manual))
                    html = Encoding.UTF8.GetString(Fetch(http, ref page, Kind.Page, CancellationToken.None));
                foreach (Match tag in Tags.Matches(html))
                {
                    string rel = "", link = "", media = "", purpose = "";
                    foreach (Match attr in Attributes.Matches(tag.Value))
                    {
                        string value = WebUtility.HtmlDecode(attr.Groups[2].Value);
                        switch (attr.Groups[1].Value.ToLowerInvariant())
                        {
                            case "rel": rel = value.ToLowerInvariant(); break;
                            case "src": case "href": link = value; break;
                            case "as": purpose = value.ToLowerInvariant(); break;
                            case "media": media = value; break;
                        }
                    }
                    Uri url;
                    if (link.Length == 0 || !Uri.TryCreate(page, link, out url) || !Trusted(url) || Portrait.IsMatch(media)) continue;
                    if ((rel.Contains("stylesheet") || purpose == "style") &&
                        url.AbsolutePath.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
                    {
                        if (styles.Count < 16 && !styles.Contains(url)) styles.Add(url);
                    }
                    else if (rel == "" || purpose == "image") Consider(choices, page, link, media);
                }
                // Accept an inline CSS fallback, never execute page scripts.
                ScanStyle(choices, page, html);
                using (var http = Client(2 * MiB, 9, manual))
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                {
                    var found = new List<Candidate>[styles.Count];
                    Parallel.For(0, styles.Count, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
                    {
                        if (deadline.IsCancellationRequested) return;
                        try
                        {
                            Uri css = styles[i];
                            byte[] raw = Fetch(http, ref css, Kind.Style, deadline.Token);
                            var list = new List<Candidate>();
                            ScanStyle(list, css, Encoding.UTF8.GetString(raw));
                            found[i] = list;
                        }
                        catch (Exception) { /* Unrelated style assets may be unavailable. */ }
                    });
                    foreach (var list in found) if (list != null) choices.AddRange(list);
                }
                var best = choices.OrderByDescending(x => x.Layout).ThenByDescending(x => x.Build).FirstOrDefault();
                if (best == null) throw new InvalidOperationException("暂未找到官网横版主视觉，请稍后重试。");
                return best.Url;
            }
            catch (InvalidOperationException) { throw; }
            catch (OperationCanceledException) { throw new InvalidOperationException("访问终末地官网超时。"); }
            catch (Exception) { throw new InvalidOperationException("无法读取终末地官网，请检查网络。"); }
        }

        internal static byte[] Download(string url, bool manual)
        {
            if (!IsArtwork(url)) throw new InvalidOperationException("仅支持终末地官网横版主视觉。");
            try
            {
                Uri image = new Uri(url);
                using (var http = Client(24 * MiB, 28, manual))
                    return Fetch(http, ref image, Kind.Image, CancellationToken.None);
            }
            catch (InvalidOperationException) { throw; }
            catch (OperationCanceledException) { throw new InvalidOperationException("主视觉下载超时，请稍后重试。"); }
            catch (Exception) { throw new InvalidOperationException("主视觉下载失败，请检查网络或图片大小。"); }
        }
    }
}
