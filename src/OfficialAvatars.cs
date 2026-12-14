using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal sealed class OperatorAvatar
    {
        internal string Key, Name, Codename;
        internal readonly OfficialAvatars.Entry Record;
        readonly Lazy<BitmapSource> image;

        internal OperatorAvatar(OfficialAvatars.Entry record, BitmapSource local)
        {
            Record = record;
            Key = record.key;
            Name = record.name;
            Codename = record.codename;
            image = new Lazy<BitmapSource>(() => local ?? OfficialAvatars.Bundled(record));
        }

        internal BitmapSource Load() { return image.Value; }
    }

    internal static class OfficialAvatars
    {
        internal sealed class Entry
        {
            public string key, name, codename, url, css, sha256;
            public bool card;
        }
        sealed class Card
        {
            internal Entry Item;
            internal string CardUrl;
            internal byte[] Bytes;
            internal BitmapSource Image;
        }
        sealed class MissingImage : IOException
        {
            internal MissingImage() : base("官网尚未提供该干员的图片。") { }
        }

        const string Page = "https://endfield.hypergryph.com/operator";
        const string Asset = @"\Ahttps://web\.hycdn\.cn/endfield/official-v[0-9]{1,3}/_next/static/";
        const int MiB = 1024 * 1024, MaxCount = 512;
        static readonly Regex Style = Rx(Asset + @"css/[a-z0-9_-]{1,128}\.css\z");
        static readonly Regex Png = Rx(Asset + @"media/[a-z0-9_-]{1,96}(?:\.[a-z0-9_-]{1,64})?\.png\z");
        static readonly Regex Key = Rx(@"\A[a-z0-9_-]{1,64}\z");
        static readonly Regex Digest = Rx(@"\A[0-9a-f]{64}\z");
        static readonly Regex CardStart = Rx(@"<div\b[^>]{0,256}?\bOperatorItem_operatorItem__[\w-]+[^>]{0,256}>");
        static readonly Regex Picture = Rx(@"<div\b[^>]{0,512}?\bOperatorItem_image__[\w-]+[^>]{0,1024}>");
        static readonly Regex DataKey = Rx(@"\bdata-key\s*=\s*[""']?([a-z0-9_-]{1,64})[""']?(?=\s|\]|>)");
        static readonly Regex Name = Rx(@"\bOperatorItem_nameText__[\w-]+[^>]{0,256}>([^<]{1,128})<");
        static readonly Regex English = Rx(@"\bOperatorItem_codename__[\w-]+[^>]{0,256}>\s*//\s*([^<]{1,128})<");
        static readonly Regex Position = Rx(@"\bOperatorItem_index__[\w-]+[^>]{0,256}>(\d{1,4})\s*/\s*(\d{1,4})<");
        static readonly Regex Sheet = Rx(@"<link\b[^>]{0,1024}?\bhref\s*=\s*[""']([^""']{1,512}\.css)[""']");
        static readonly Regex IconRule = Rx(@"\b__\d+-Operator_image__[\w-]+\s*\[\s*data-key\s*=[^\]]{1,72}\]\s*\{[^{}]{1,1024}\}");
        static readonly Regex Background = Rx(@"\bbackground-image\s*:\s*url\(\s*[""']?([^""'\s()]{1,512})[""']?\s*\)");

        static readonly object state = new object();
        static readonly SemaphoreSlim updating = new SemaphoreSlim(1, 1);
        static readonly Lazy<Entry[]> originals = new Lazy<Entry[]>(() => ParseIndex(
            Embedded("Avatars.avatars.json", MiB)));
        static List<OperatorAvatar> catalog;
        static string loadedFrom;
        static string Root { get { return Path.Combine(Prefs.Folder, "OfficialAvatars"); } }

        static Regex Rx(string pattern)
        {
            return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        static string Field(Regex pattern, string text)
        {
            return WebUtility.HtmlDecode(pattern.Match(text).Groups[1].Value).Trim();
        }
        static bool Label(string value)
        {
            return !String.IsNullOrWhiteSpace(value) && value.Length <= 80 &&
                !value.Any(c => Char.IsControl(c) || c == '<' || c == '>');
        }
        static bool Identity(Entry e)
        {
            return e != null && Key.IsMatch(e.key ?? "") && Label(e.name) && Label(e.codename) &&
                Png.IsMatch(e.url ?? "");
        }
        static string Hash(byte[] bytes)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        static byte[] Read(Stream s, int cap)
        {
            using (s)
            {
                if (s == null || s.Length < 1 || s.Length > cap) throw new InvalidDataException("头像资源大小异常。");
                var data = new byte[s.Length];
                for (int i = 0; i < data.Length; )
                {
                    int n = s.Read(data, i, data.Length - i);
                    if (n == 0) throw new EndOfStreamException();
                    i += n;
                }
                return data;
            }
        }
        static byte[] Embedded(string name, int cap)
        {
            return Read(typeof(OfficialAvatars).Assembly.GetManifestResourceStream(name), cap);
        }
        static byte[] Local(string path, int cap)
        {
            return Read(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete), cap);
        }
        static Entry[] ParseIndex(byte[] bytes)
        {
            var data = new JavaScriptSerializer { RecursionLimit = 8 }.Deserialize<Entry[]>(
                Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
            if (data == null || data.Length > MaxCount) throw InvalidList();
            return data;
        }
        static BitmapSource Decode(byte[] data, Entry e)
        {
            if (data == null || data.Length < 45 || data.Length > 2 * MiB || data[0] != 137 ||
                Encoding.ASCII.GetString(data, 1, 7) != "PNG\r\n\u001a\n" ||
                Encoding.ASCII.GetString(data, 12, 4) != "IHDR" ||
                Encoding.ASCII.GetString(data, data.Length - 8, 4) != "IEND" ||
                Hash(data) != e.sha256) throw new InvalidDataException("干员头像校验失败。");
            int w = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(data, 16));
            int h = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(data, 20));
            if (w < 32 || h < 32 || w > 1024 || h > 1024 || w > h * 2 || h > w * 2)
                throw new InvalidDataException("干员头像尺寸异常。");
            using (var input = new MemoryStream(data, false))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.StreamSource = input;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                image.DecodePixelWidth = Math.Min(w, 240);
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
        internal static BitmapSource Bundled(Entry item)
        {
            return Decode(Embedded("Avatars." + item.key + ".png", 2 * MiB), item);
        }

        // Never wait for the network lock on the UI thread. A fresh snapshot
        // becomes visible only after its complete index has been committed.
        internal static List<OperatorAvatar> All()
        {
            string root = Root;
            lock (state)
            {
                if (catalog == null || loadedFrom != root)
                {
                    catalog = Offline(root);
                    loadedFrom = root;
                }
                return new List<OperatorAvatar>(catalog);
            }
        }
        static List<OperatorAvatar> Offline(string root)
        {
            var list = new List<OperatorAvatar>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in originals.Value)
                if (Identity(e) && Digest.IsMatch(e.sha256 ?? "") && names.Add(e.key))
                    list.Add(new OperatorAvatar(e, null));
            var extra = new List<OperatorAvatar>();
            string index = Path.Combine(root, "index.json");
            if (!File.Exists(index)) return list;
            Entry[] cached;
            try { cached = ParseIndex(Local(index, MiB)); }
            catch (Exception) { return list; }
            foreach (var e in cached)
            {
                if (!Identity(e) || !Digest.IsMatch(e.sha256 ?? "") || names.Contains(e.key)) continue;
                try
                {
                    var image = Decode(Local(Path.Combine(root, e.sha256 + ".png"), 2 * MiB), e);
                    extra.Add(new OperatorAvatar(e, image));
                    names.Add(e.key);
                }
                catch (Exception) { } // A damaged addition cannot hide the bundled gallery.
            }
            extra.AddRange(list);
            return extra;
        }

        static InvalidDataException InvalidList()
        {
            return new InvalidDataException("官网干员列表格式已变化，已保留现有头像。");
        }
        static List<Card> Cards(string html)
        {
            var starts = CardStart.Matches(html);
            if (starts.Count < 1 || starts.Count > MaxCount) throw InvalidList();
            var result = new List<Card>();
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < starts.Count; i++)
            {
                int start = starts[i].Index;
                int end = i + 1 < starts.Count ? starts[i + 1].Index : html.Length;
                string card = html.Substring(start, Math.Min(end - start, 8192)).Replace("<!-- -->", "");
                string picture = Picture.Match(card).Value;
                var item = new Entry { key = Field(DataKey, picture), name = Field(Name, card),
                    codename = Field(English, card), url = Field(Background, picture), card = true };
                Match number = Position.Match(card);
                if (!Identity(item) || !keys.Add(item.key) || !number.Success ||
                    Int32.Parse(number.Groups[1].Value) != i + 1 ||
                    Int32.Parse(number.Groups[2].Value) != starts.Count) throw InvalidList();
                result.Add(new Card { Item = item, CardUrl = item.url });
            }
            return result;
        }
        static void Icons(string html, List<Card> cards, List<Card> needed, Func<string, byte[]> fetch)
        {
            var urls = Sheet.Matches(html).Cast<Match>().Select(m => m.Groups[1].Value)
                .Where(url => Style.IsMatch(url)).Distinct().Take(18).ToList();
            // Prefer a previously verified sheet only if the current page
            // actually links it. Hash changes are discovered from live HTML.
            var preferred = new HashSet<string>(originals.Value.Select(e => e.css));
            bool recognized = false;
            foreach (string url in urls.OrderByDescending(preferred.Contains))
            {
                string css = Encoding.UTF8.GetString(fetch(url));
                foreach (Match rule in IconRule.Matches(css))
                {
                    string key = Field(DataKey, rule.Value);
                    if (!cards.Any(c => c.Item.key == key)) continue;
                    string image = Field(Background, rule.Value);
                    if (!Png.IsMatch(image)) throw InvalidList();
                    recognized = true;
                    var card = needed.Find(c => c.Item.key == key);
                    if (card != null) { card.Item.url = image; card.Item.css = url; card.Item.card = false; }
                }
                if (needed.All(c => !c.Item.card)) break;
            }
            // Falling back to the linked card is reasonable for one missing
            // operator, but not when the entire avatar stylesheet disappeared.
            if (!recognized) throw InvalidList();
        }

        static void Atomic(string destination, byte[] data)
        {
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(data, 0, data.Length);
                    file.Flush(true);
                }
                if (File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
            }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } }
        }

        static int Refresh(Func<string, byte[]> fetch, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string root = Root;
            var old = All();
            var known = old.ToDictionary(a => a.Record.key, StringComparer.OrdinalIgnoreCase);
            string html = Encoding.UTF8.GetString(fetch(Page));
            var cards = Cards(html);
            token.ThrowIfCancellationRequested();
            var needed = cards.Where(c => !known.ContainsKey(c.Item.key) || known[c.Item.key].Record.card).ToList();
            if (needed.Count == 0) return 0;
            Icons(html, cards, needed, fetch);
            int added = 0, total = 0;
            var changes = new List<Card>();
            foreach (var c in needed)
            {
                token.ThrowIfCancellationRequested();
                if (c.Item.card && known.ContainsKey(c.Item.key)) continue;
                byte[] data;
                try { data = fetch(c.Item.url); }
                catch (MissingImage)
                {
                    // New releases can advertise the switcher asset before
                    // the CDN has published it. Never substitute corrupt data.
                    if (c.Item.card) throw;
                    if (known.ContainsKey(c.Item.key)) continue;
                    c.Item.url = c.CardUrl;
                    c.Item.card = true;
                    c.Item.css = null;
                    data = fetch(c.CardUrl);
                }
                total += data.Length;
                if (total > 24 * MiB) throw new InvalidDataException("本次头像下载总量超出限制。");
                c.Item.sha256 = Hash(data);
                c.Image = Decode(data, c.Item);
                c.Bytes = data;
                changes.Add(c);
                if (!known.ContainsKey(c.Item.key)) added++;
            }
            if (changes.Count == 0) return 0;
            var bundled = new HashSet<string>(originals.Value.Select(e => e.key), StringComparer.OrdinalIgnoreCase);
            var next = changes.Select(c => new OperatorAvatar(c.Item, c.Image)).ToList();
            var replaced = new HashSet<string>(next.Select(a => a.Key), StringComparer.OrdinalIgnoreCase);
            next.AddRange(old.Where(a => !replaced.Contains(a.Record.key)));
            var local = next.Where(a => !bundled.Contains(a.Record.key)).Select(a => a.Record).ToArray();
            if (local.Length > MaxCount) throw InvalidList();
            byte[] index = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(local));
            if (index.Length > MiB) throw InvalidList();
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(root);
            // Content-addressed PNGs are immutable for existing readers. The
            // index is the only commit point, so failures preserve old entries.
            foreach (var c in changes)
            {
                token.ThrowIfCancellationRequested();
                Atomic(Path.Combine(root, c.Item.sha256 + ".png"), c.Bytes);
            }
            token.ThrowIfCancellationRequested();
            Atomic(Path.Combine(root, "index.json"), index);
            lock (state) { catalog = next; loadedFrom = root; }
            return added;
        }

        static byte[] Fetch(HttpClient client, string url, CancellationToken token)
        {
            bool page = url == Page, css = Style.IsMatch(url);
            if (!page && !css && !Png.IsMatch(url)) throw InvalidList();
            using (var reply = client.GetAsync(url, token).GetAwaiter().GetResult())
            {
                if (!page && !css && (reply.StatusCode == HttpStatusCode.NotFound ||
                    reply.StatusCode == HttpStatusCode.Gone)) throw new MissingImage();
                if (reply.StatusCode != HttpStatusCode.OK)
                    throw new InvalidDataException("官网资源暂不可用（" + (int)reply.StatusCode + "）。");
                var header = reply.Content.Headers.ContentType;
                string mime = header == null ? "" : header.MediaType.ToLowerInvariant();
                if (mime != (page ? "text/html" : css ? "text/css" : "image/png")) throw InvalidList();
                byte[] bytes = reply.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                if (bytes.Length == 0 || bytes.Length > (css ? MiB : 2 * MiB)) throw InvalidList();
                return bytes;
            }
        }
        internal static int Update(bool manual, CancellationToken token)
        {
            updating.Wait(token);
            try
            {
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var client = new HttpClient(new HttpClientHandler {
                    AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                    SslProtocols = SslProtocols.Tls12,
                    AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip
                }) { Timeout = TimeSpan.FromSeconds(14), MaxResponseContentBufferSize = 2 * MiB })
                {
                    limit.CancelAfter(TimeSpan.FromSeconds(70));
                    client.DefaultRequestHeaders.Referrer = new Uri(Page);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) RelayMonitor");
                    if (manual) client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue {
                        NoCache = true, NoStore = true, MaxAge = TimeSpan.Zero };
                    return Refresh(url => Fetch(client, url, limit.Token), limit.Token);
                }
            }
            catch (OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("干员头像检查超时，请稍后再试。");
            }
            catch (HttpRequestException) { throw new IOException("无法连接终末地官网，请稍后再试。"); }
            catch (RegexMatchTimeoutException) { throw InvalidList(); }
            finally { updating.Release(); }
        }
    }
}
