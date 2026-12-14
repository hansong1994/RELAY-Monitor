using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal static class LocalAvatars
    {
        const int Edge = 1024, MaxPng = 5 * 1024 * 1024, Magic = 0x31414C52; // RLA1
        const string Prefix = "local-";
        static readonly object Gate = new object();
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static string Folder { get { return Path.Combine(Prefs.Folder, "IslandAvatars"); } }

        sealed class Entry
        {
            internal string Id, Title;
            internal long Ticks;
            internal BitmapSource Image;
        }

        static bool ValidId(string id)
        {
            if (id == null || id.Length != Prefix.Length + 64 || !id.StartsWith(Prefix, StringComparison.Ordinal))
                return false;
            for (int i = Prefix.Length; i < id.Length; i++)
            {
                char c = id[i];
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            }
            return true;
        }

        static bool ValidTitle(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && name != "." && name != ".." &&
                name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        static string FileFor(string id)
        {
            if (!ValidId(id)) throw new InvalidDataException("本地头像编号无效。");
            return Path.Combine(Folder, id + ".rla");
        }

        static void CheckFolder(bool create)
        {
            foreach (string dir in new[] { Prefs.Folder, Folder })
            {
                if (create && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                if ((File.GetAttributes(dir) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new IOException("本地头像目录不可用。");
            }
        }

        static byte[] Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(bytes);
        }

        static string Identifier(byte[] hash)
        {
            return Prefix + BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }

        // Decode and orient before resampling. Copy only pixels into the PNG to
        // retain transparency without transferring EXIF, GPS or the source path.
        static byte[] Encode(byte[] original)
        {
            BitmapSource image = LocalImage.Decode(original, Edge);
            int w = image.PixelWidth, h = image.PixelHeight;
            if (Math.Max(w, h) > Edge)
            {
                double scale = (double)Edge / Math.Max(w, h);
                var transform = new ScaleTransform(Math.Max(1, Math.Round(w * scale)) / w,
                                                   Math.Max(1, Math.Round(h * scale)) / h);
                image = new TransformedBitmap(image, transform);
                w = image.PixelWidth;
                h = image.PixelHeight;
            }
            if (w < 1 || h < 1 || w > Edge || h > Edge) throw new InvalidDataException("头像尺寸无效。");
            if (image.Format != PixelFormats.Bgra32)
                image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[4 * w * h];
            image.CopyPixels(pixels, 4 * w, 0);
            var clean = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, 4 * w);
            using (var output = new MemoryStream())
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(clean));
                encoder.Save(output);
                if (output.Length > MaxPng) throw new InvalidDataException("头像编码过大。");
                return output.ToArray();
            }
        }

        // Enumeration reads just the bounded header. The ID hashes the original
        // file, while a separate digest protects the normalized image on disk.
        static Entry Read(string id, bool load, bool thumbnail = false)
        {
            if (!ValidId(id)) return null;
            try
            {
                CheckFolder(false);
                string file = FileFor(id);
                if ((File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return null;
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var r = new BinaryReader(stream, Utf8))
                {
                    if (r.ReadInt32() != Magic) return null;
                    long ticks = r.ReadInt64();
                    int nameBytes = r.ReadUInt16(), count = r.ReadInt32();
                    if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks || nameBytes < 1 || nameBytes > 1024 ||
                        count < 33 || count > MaxPng || stream.Length - stream.Position != 64L + nameBytes + count ||
                        Identifier(r.ReadBytes(32)) != id) return null;
                    var digest = r.ReadBytes(32);
                    string title = Utf8.GetString(r.ReadBytes(nameBytes));
                    if (!ValidTitle(title)) return null;
                    var entry = new Entry { Id = id, Title = title, Ticks = ticks };
                    if (load)
                    {
                        var data = r.ReadBytes(count);
                        if (data.Length != count || !Hash(data).SequenceEqual(digest) ||
                            data[0] != 137 || data[1] != 80 || data[2] != 78 || data[3] != 71) return null;
                        var bitmap = LocalImage.Decode(data, thumbnail ? 128 : Edge);
                        if (bitmap.PixelWidth > Edge || bitmap.PixelHeight > Edge) return null;
                        if (!thumbnail) entry.Image = bitmap;
                        else
                        {
                            // Copy just the thumbnail pixels so the gallery doesn't hold 32 full PNGs.
                            var frame = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
                            int w = frame.PixelWidth, h = frame.PixelHeight;
                            var pixels = new byte[w * h * 4];
                            frame.CopyPixels(pixels, w * 4, 0);
                            entry.Image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
                            entry.Image.Freeze();
                        }
                    }
                    return entry;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidDataException) { }
            catch (DecoderFallbackException) { }
            catch (System.Security.SecurityException) { }
            return null;
        }

        internal static string Import(string path)
        {
            string title = Path.GetFileNameWithoutExtension(path);
            if (!ValidTitle(title)) title = "本地头像";
            byte[] bytes;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(file))
            {
                long size = file.Length;
                if (size < 16 || size > LocalImage.MaxBytes)
                    throw new InvalidDataException("请选择不超过 32 MiB 的有效图片。");
                bytes = reader.ReadBytes((int)size);
                if (bytes.Length != size) throw new InvalidDataException("未能完整读取图片。");
            }
            var sourceHash = Hash(bytes);
            string id = Identifier(sourceHash);
            string target = FileFor(id);
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("不能覆盖原始图片。");
            lock (Gate)
            {
                if (Read(id, true) != null) return id;
                var png = Encode(bytes);
                CheckFolder(true);
                bool repair = File.Exists(target);
                if (repair && Read(id, false) == null)
                    throw new IOException("头像目录中存在无法验证的同名文件。");
                string temp = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".tmp");
                bool created = false;
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var writer = new BinaryWriter(stream, Utf8))
                    {
                        created = true;
                        var name = Utf8.GetBytes(title);
                        writer.Write(Magic);
                        writer.Write(DateTime.UtcNow.Ticks);
                        writer.Write((ushort)name.Length);
                        writer.Write(png.Length);
                        writer.Write(sourceHash);
                        writer.Write(Hash(png));
                        writer.Write(name);
                        writer.Write(png);
                        writer.Flush();
                        stream.Flush(true);
                    }
                    if (repair) File.Replace(temp, target, null);
                    else File.Move(temp, target);
                    created = false;
                }
                finally { if (created) File.Delete(temp); }
                return id;
            }
        }

        internal static IEnumerable<string> All()
        {
            var entries = new List<Entry>();
            try
            {
                CheckFolder(false);
                foreach (string path in Directory.EnumerateFiles(Folder, "*.rla", SearchOption.TopDirectoryOnly))
                {
                    string id = Path.GetFileNameWithoutExtension(path);
                    if (!ValidId(id) || !string.Equals(path, FileFor(id), StringComparison.OrdinalIgnoreCase)) continue;
                    var item = Read(id, false);
                    if (item != null) entries.Add(item);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return entries.OrderByDescending(e => e.Ticks).ThenBy(e => e.Id, StringComparer.Ordinal).Select(e => e.Id).ToArray();
        }

        internal static string Name(string id)
        {
            var item = Read(id, false);
            return item == null ? null : item.Title;
        }

        internal static BitmapSource Load(string id)
        {
            var item = Read(id, true);
            return item == null ? null : item.Image;
        }

        internal static BitmapSource Thumbnail(string id)
        {
            var item = Read(id, true, true);
            return item == null ? null : item.Image;
        }

        internal static void Remove(string id)
        {
            lock (Gate)
            {
                if (Read(id, false) != null) File.Delete(FileFor(id));
            }
        }
    }
}
