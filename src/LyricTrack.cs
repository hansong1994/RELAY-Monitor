using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Relay
{
    // Immutable after construction. Playback only performs a binary search
    // and returns references to the original, already cleaned strings.
    internal sealed class LyricTrack
    {
        const int Limit = 2 * 1024 * 1024, MaxEvents = 32768, MaxLine = 8192;
        const int TranslationTolerance = 350;
        static readonly char[] Newlines = { '\r', '\n' };
        static readonly Regex Stamp = new Regex(
            @"^(?:([0-9]{1,2}):(?=[0-9]{1,2}:[0-9]{1,2}[.,]))?([0-9]{1,4}):([0-9]{1,2})(?:[.,:]([0-9]{1,9}))?$",
            RegexOptions.CultureInvariant);
        static readonly Regex WordStamp = new Regex(
            @"<(?:[0-9]{1,4}:[0-9]{1,2}(?:[.,:][0-9]{1,9})?|[0-9]{1,10},[0-9]{1,10},[0-9]{1,5})>",
            RegexOptions.CultureInvariant);
        static readonly Regex WordTiming = new Regex(@"\([0-9]{1,10},[0-9]{1,10},[0-9]{1,5}\)",
            RegexOptions.CultureInvariant);

        sealed class Cue
        {
            internal long At;
            internal string Text, Inline = "", Matched;
            internal int Distance = TranslationTolerance + 1;
        }

        readonly Cue[] cues;
        LyricTrack(Cue[] lines) { cues = lines; }
        internal int Count { get { return cues.Length; } }
        internal string Line(int index) { return index >= 0 && index < Count ? cues[index].Text : ""; }
        internal string Translation(int index)
        {
            if (index < 0 || index >= Count) return "";
            return cues[index].Matched ?? cues[index].Inline;
        }

        internal int IndexAt(long milliseconds)
        {
            int lo = 0, hi = Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (cues[mid].At <= milliseconds) lo = mid + 1;
                else hi = mid;
            }
            return lo - 1;
        }

        internal static LyricTrack Parse(string lrc, string translated = null)
        {
            int offset;
            Cue[] lines = ReadCues(lrc, 0, out offset);
            if (lines == null) return null;
            var track = new LyricTrack(lines);
            // Translations from the same recording usually omit the offset.
            // An explicit translation offset still takes precedence.
            int ignored;
            Cue[] other = ReadCues(translated, offset, out ignored);
            if (other != null)
                foreach (var cue in other) track.MatchTranslation(cue);
            return track;
        }

        void MatchTranslation(Cue other)
        {
            if (other.Text.Length == 0) return;
            int i = IndexAt(other.At);
            if (i < 0 || (i + 1 < Count && cues[i + 1].At - other.At < other.At - cues[i].At)) i++;
            var line = cues[i];
            long distance = Math.Abs(other.At - line.At);
            // A nearer translation always wins. Never push an unmatched line
            // across a pause or onto the next sentence to fill a missing match.
            if (line.Text.Length == 0 || distance >= line.Distance) return;
            line.Distance = (int)distance;
            // An exact copy of the original cancels an earlier, looser match
            // without discarding a translation embedded in the original LRC.
            line.Matched = line.Text != other.Text ? other.Text :
                other.Inline.Length > 0 ? other.Inline : null;
        }

        static Cue[] ReadCues(string source, int inheritedOffset, out int offset)
        {
            offset = inheritedOffset;
            if (String.IsNullOrEmpty(source) || source.Length > Limit || source.IndexOf('\0') >= 0) return null;
            if (source.IndexOfAny(Newlines) < 0 && source.Contains("\\n"))
                source = source.Replace("\\r\\n", "\n").Replace("\\n", "\n");
            var map = new SortedDictionary<long, Cue>();
            var stamps = new List<long>();
            int events = 0;
            for (int cursor = 0; cursor < source.Length; )
            {
                int end = source.IndexOfAny(Newlines, cursor);
                if (end < 0) end = source.Length;
                int pos = cursor;
                cursor = end + 1;
                if (end - pos > MaxLine) return null;
                while (pos < end && (Char.IsWhiteSpace(source[pos]) || source[pos] == '\ufeff')) pos++;
                if (pos == end || source[pos] != '[') continue;
                stamps.Clear();
                bool wordTimed = false;
                while (pos < end && source[pos] == '[')
                {
                    int close = source.IndexOf(']', pos, Math.Min(end - pos, 64));
                    if (close < 0) break;
                    string token = source.Substring(pos + 1, close - pos - 1).Trim();
                    long time;
                    bool yrc;
                    if (TryTime(token, out time, out yrc))
                    {
                        if (++events > MaxEvents || stamps.Count >= 512) return null;
                        stamps.Add(time);
                        wordTimed |= yrc;
                    }
                    else if (token.StartsWith("offset:", StringComparison.OrdinalIgnoreCase))
                    {
                        int ms;
                        if (Int32.TryParse(token.Substring(7).Trim(), NumberStyles.AllowLeadingSign,
                            CultureInfo.InvariantCulture, out ms) && ms >= -86400000 && ms <= 86400000)
                            offset = ms;
                    }
                    else if (stamps.Count != 0) break; // Literal brackets in a lyric.
                    pos = close + 1;
                    while (pos < end && Char.IsWhiteSpace(source[pos])) pos++;
                }
                if (stamps.Count == 0) continue;
                string text = source.Substring(pos, end - pos).Trim();
                if (text.IndexOf('<') >= 0) text = WordStamp.Replace(text, "").Trim();
                if (wordTimed) text = WordTiming.Replace(text, "").Trim();
                foreach (long at in stamps)
                {
                    Cue line;
                    if (!map.TryGetValue(at, out line)) map.Add(at, new Cue { Text = text });
                    else if (line.Text.Length == 0) line.Text = text;
                    else if (line.Inline.Length == 0 && text.Length != 0 && line.Text != text) line.Inline = text;
                }
            }
            var result = new List<Cue>(map.Count);
            foreach (var pair in map)
            {
                // LRC positive offset advances display. Apply after reading
                // the whole file, as metadata sometimes follows the lyrics.
                Cue cue = pair.Value;
                cue.At = Math.Max(0L, pair.Key - offset);
                if (cue.At == 0 && result.Count != 0) result[0] = cue;
                else result.Add(cue);
            }
            // Timed blanks are real clear-screen events, but a track with
            // only those events must not masquerade as a successful match.
            return result.Exists(c => c.Text.Length != 0) ? result.ToArray() : null;
        }

        static bool TryTime(string token, out long milliseconds, out bool wordTimed)
        {
            milliseconds = 0;
            wordTimed = false;
            var m = Stamp.Match(token);
            if (m.Success)
            {
                int h = m.Groups[1].Success ? Int32.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
                int min = Int32.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                int sec = Int32.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                if (sec >= 60 || (m.Groups[1].Success && min >= 60)) return false;
                string fraction = m.Groups[4].Value;
                int ms = 0;
                for (int i = 0; i < 3; i++) ms = ms * 10 + (i < fraction.Length ? fraction[i] - '0' : 0);
                milliseconds = ((h * 60L + min) * 60 + sec) * 1000 + ms;
                return true;
            }
            // NetEase word-timed rows use [startMs,durationMs] followed by
            // (wordStartMs,durationMs,flag) markers. Only line timing is needed.
            int comma = token.IndexOf(',');
            long duration;
            if (comma <= 0 || comma > 10 || token.Length - comma > 11 ||
                !Int64.TryParse(token.Substring(0, comma), NumberStyles.None, CultureInfo.InvariantCulture, out milliseconds) ||
                !Int64.TryParse(token.Substring(comma + 1), NumberStyles.None, CultureInfo.InvariantCulture, out duration))
                return false;
            wordTimed = true;
            return true;
        }

        internal static string ReadLrc(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.StartsWith(@"\\") || path.StartsWith("//")) return null;
            try
            {
                string full = Path.GetFullPath(path);
                if (full.Length < 3 || full[1] != ':' || full.IndexOf(':', 2) >= 0 ||
                    new DriveInfo(full.Substring(0, 3)).DriveType == DriveType.Network) return null;
                if ((File.GetAttributes(full) & (FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0) return null;
                byte[] data;
                using (var file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long length = file.Length;
                    if (length < 1 || length > Limit) return null;
                    using (var reader = new BinaryReader(file)) data = reader.ReadBytes((int)length);
                    if (data.Length != length) return null;
                }
                Encoding encoding = new UTF8Encoding(false, true);
                int n = data.Length, skip = 0;
                if (n >= 4 && data[0] == 255 && data[1] == 254 && data[2] == 0 && data[3] == 0)
                { encoding = new UTF32Encoding(false, false, true); skip = 4; }
                else if (n >= 4 && data[0] == 0 && data[1] == 0 && data[2] == 254 && data[3] == 255)
                { encoding = new UTF32Encoding(true, false, true); skip = 4; }
                else if (n >= 2 && data[0] == 255 && data[1] == 254)
                { encoding = new UnicodeEncoding(false, false, true); skip = 2; }
                else if (n >= 2 && data[0] == 254 && data[1] == 255)
                { encoding = new UnicodeEncoding(true, false, true); skip = 2; }
                else if (n >= 3 && data[0] == 239 && data[1] == 187 && data[2] == 191) skip = 3;
                string text;
                try { text = encoding.GetString(data, skip, n - skip); }
                catch (DecoderFallbackException)
                {
                    if (skip != 0) return null;
                    text = Encoding.GetEncoding(54936, EncoderFallback.ExceptionFallback,
                        DecoderFallback.ExceptionFallback).GetString(data);
                }
                return String.IsNullOrWhiteSpace(text) || text.IndexOf('\0') >= 0 ? null : text;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (System.Security.SecurityException) { }
            return null;
        }
    }
}
