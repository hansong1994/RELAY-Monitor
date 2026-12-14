using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    // Keep the user's source independent of any generated tray/shortcut ICO.
    internal static class IconPicture
    {
        const int Edge = 768, MaxPng = 4 * 1024 * 1024;
        static readonly object Gate = new object();
        static string Target { get { return Path.Combine(Prefs.Folder, "IconPicture.png"); } }

        static InvalidDataException Invalid()
        {
            return new InvalidDataException("图标图片损坏或格式不受支持，请选择 ICO、PNG、BMP、JPEG 或 WebP 文件。");
        }

        static byte[] Read(string path, int limit)
        {
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                if (input.Length < 16) throw Invalid();
                if (input.Length > limit) throw new InvalidDataException("图标图片不能超过 32 MiB。");
                var bytes = new byte[input.Length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int n = input.Read(bytes, offset, bytes.Length - offset);
                    if (n == 0) throw Invalid();
                    offset += n;
                }
                return bytes;
            }
        }

        sealed class Frame
        {
            internal int Entry, Offset, Size, Width, Height, Depth;
            internal bool Png;
        }

        static bool IsPng(byte[] data, int start)
        {
            return BitConverter.ToUInt64(data, start) == 0x0A1A0A0D474E5089UL;
        }

        // Parse the bounded directory first. Decode only one candidate at a
        // time, so a corrupt small variant cannot spoil a usable large one.
        static BitmapSource FromIcon(byte[] bytes)
        {
            int count = BitConverter.ToUInt16(bytes, 4);
            int end = 6 + count * 16;
            if (count == 0 || count > 256 || end > bytes.Length) throw Invalid();
            var frames = new List<Frame>();
            for (int i = 0; i < count; i++)
            {
                int p = 6 + 16 * i;
                int size = BitConverter.ToInt32(bytes, p + 8), offset = BitConverter.ToInt32(bytes, p + 12);
                if (size < 24 || offset < end || offset > bytes.Length - size) continue;
                int w = bytes[p] == 0 ? 256 : bytes[p], h = bytes[p + 1] == 0 ? 256 : bytes[p + 1];
                bool png = IsPng(bytes, offset);
                if (png)
                {
                    // The ICO width/height bytes saturate at 256. Use the
                    // embedded PNG dimensions for larger high-DPI variants.
                    w = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, offset + 16));
                    h = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, offset + 20));
                    if (w < 1 || h < 1 || w > 16384 || h > 16384 || (long)w * h > 64000000) continue;
                }
                else
                {
                    // The DIB height includes the XOR image and AND mask.
                    int header = BitConverter.ToInt32(bytes, offset);
                    if (header < 40 || header > size || BitConverter.ToInt32(bytes, offset + 4) != w ||
                        BitConverter.ToInt32(bytes, offset + 8) != h * 2) continue;
                }
                frames.Add(new Frame { Entry = p, Offset = offset, Size = size, Width = w, Height = h,
                    Depth = BitConverter.ToUInt16(bytes, p + 6), Png = png });
            }
            frames.Sort(delegate(Frame a, Frame b)
            {
                int byArea = (b.Width * b.Height).CompareTo(a.Width * a.Height);
                return byArea != 0 ? byArea : b.Depth.CompareTo(a.Depth);
            });
            long budget = 2L * LocalImage.MaxBytes;
            foreach (var frame in frames)
            {
                budget -= frame.Size;
                if (budget < 0) break;
                try
                {
                    if (frame.Png)
                    {
                        var png = new byte[frame.Size];
                        Buffer.BlockCopy(bytes, frame.Offset, png, 0, frame.Size);
                        return Pixels(LocalImage.Decode(png, Edge));
                    }
                    // A single-entry ICO lets WIC apply legacy transparency
                    // masks without asking it to load the entire collection.
                    var icon = new byte[22 + frame.Size];
                    icon[2] = icon[4] = 1;
                    Buffer.BlockCopy(bytes, frame.Entry, icon, 6, 12);
                    icon[18] = 22;
                    Buffer.BlockCopy(bytes, frame.Offset, icon, 22, frame.Size);
                    using (var source = new MemoryStream(icon, false))
                    {
                        var decoded = new IconBitmapDecoder(source, BitmapCreateOptions.IgnoreColorProfile,
                            BitmapCacheOption.OnLoad).Frames[0];
                        if (decoded.PixelWidth == frame.Width && decoded.PixelHeight == frame.Height)
                            return Pixels(decoded);
                    }
                }
                catch (Exception ex)
                {
                    if (ex is OutOfMemoryException) throw;
                    // Try the next smaller representation.
                }
            }
            throw Invalid();
        }

        static BitmapSource Pixels(BitmapSource image)
        {
            int width = image.PixelWidth, height = image.PixelHeight;
            if (Math.Max(width, height) > Edge)
            {
                double scale = Edge / (double)Math.Max(width, height);
                image = new TransformedBitmap(image, new ScaleTransform(
                    Math.Max(1, Math.Round(width * scale)) / width, Math.Max(1, Math.Round(height * scale)) / height));
                width = image.PixelWidth;
                height = image.PixelHeight;
            }
            if (width < 1 || width > Edge || height < 1 || height > Edge) throw Invalid();
            if (image.Format != PixelFormats.Bgra32)
                image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int stride = width * 4;
            var data = new byte[stride * height];
            image.CopyPixels(data, stride, 0);
            // Transfer only straight-alpha pixels, discarding metadata, paths,
            // color profiles and any references to the input stream.
            var clean = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, data, stride);
            clean.Freeze();
            return clean;
        }

        static BitmapSource DecodeCopy(byte[] bytes)
        {
            if (bytes.Length < 45 || !IsPng(bytes, 0)) throw Invalid();
            int width = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 16));
            int height = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 20));
            if (width < 1 || height < 1 || width > Edge || height > Edge) throw Invalid();
            var image = LocalImage.Decode(bytes, 0);
            if (image.PixelWidth != width || image.PixelHeight != height) throw Invalid();
            return Pixels(image);
        }

        internal static BitmapSource Import(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw Invalid();
            var bytes = Read(path, LocalImage.MaxBytes);
            var clean = BitConverter.ToUInt32(bytes, 0) == 0x00010000U
                ? FromIcon(bytes) : Pixels(LocalImage.Decode(bytes, Edge));
            byte[] png;
            using (var output = new MemoryStream())
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(clean));
                encoder.Save(output);
                if (output.Length > MaxPng) throw Invalid();
                png = output.ToArray();
            }
            var verified = DecodeCopy(png);
            lock (Gate)
            {
                Directory.CreateDirectory(Prefs.Folder);
                string target = Target;
                string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        output.Write(png, 0, png.Length);
                        output.Flush(true);
                    }
                    if (File.Exists(target)) File.Replace(temp, target, null);
                    else File.Move(temp, target);
                }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
                }
            }
            return verified;
        }

        internal static BitmapSource Load()
        {
            try
            {
                lock (Gate)
                {
                    string file = Target;
                    return File.Exists(file) ? DecodeCopy(Read(file, MaxPng)) : null;
                }
            }
            catch (Exception) { return null; }
        }
    }
}
