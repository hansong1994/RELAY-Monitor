using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    // Local images are supplied as bytes. A path or URI is never passed to WIC.
    internal static class LocalImage
    {
        internal const int MaxBytes = 32 * 1024 * 1024;
        const int MaxSide = 16384;
        const long MaxPixels = 64000000L;

        internal static BitmapImage Decode(byte[] bytes, int width)
        {
            if (bytes == null || bytes.Length < 16) throw Invalid();
            if (bytes.Length > MaxBytes) throw new InvalidDataException("图片文件不能超过 32 MiB。");
            bool webp = Tag(bytes, 0, "RIFF") && Tag(bytes, 8, "WEBP");
            int w = 0, h = 0, orientation = 1;
            if (bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255)
                JpegHeader(bytes, ref w, ref h, ref orientation);
            else if (bytes[0] == 137 && Tag(bytes, 1, "PNG\r\n\u001a\n"))
                PngHeader(bytes, ref w, ref h, ref orientation);
            else if (Tag(bytes, 0, "BM"))
                BmpHeader(bytes, ref w, ref h);
            else if (webp)
                WebpHeader(bytes, ref w, ref h, ref orientation);
            else throw new InvalidDataException("请选择 JPEG、PNG、BMP 或系统支持的 WebP 图片。");

            if (w <= 0 || h <= 0) throw Invalid();
            if (w > MaxSide || h > MaxSide || (long)w * h > MaxPixels)
                throw new InvalidDataException("图片单边不能超过 16384 像素，总像素不能超过 6400 万。");

            try
            {
                // Check native decoder dimensions before asking for any pixels.
                using (var input = new MemoryStream(bytes, false))
                {
                    var head = BitmapDecoder.Create(input, BitmapCreateOptions.IgnoreColorProfile |
                        BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                    if (head.Frames.Count == 0 || head.Frames[0].PixelWidth != w || head.Frames[0].PixelHeight != h)
                        throw Invalid();
                }
                bool swap = orientation >= 5;
                int originalWidth = swap ? h : w;
                int target = width <= 0 ? originalWidth : Math.Min(width, originalWidth);
                // Bound memory for tall panoramas, especially while caching thumbnails.
                int originalHeight = swap ? w : h;
                if (width > 0 && originalHeight > width * 2)
                    target = Math.Max(1, Math.Min(target, (int)((long)originalWidth * width * 2 / originalHeight)));
                Rotation rotation = orientation == 3 || orientation == 4 ? Rotation.Rotate180 :
                                    orientation == 5 || orientation == 6 ? Rotation.Rotate90 :
                                    orientation == 7 || orientation == 8 ? Rotation.Rotate270 : Rotation.Rotate0;
                BitmapImage image;
                using (var stream = new MemoryStream(bytes, false))
                    image = Load(stream, swap ? 0 : target, swap ? target : 0, rotation);

                if (orientation != 2 && orientation != 4 && orientation != 5 && orientation != 7)
                    return image;

                // WPF exposes rotation on BitmapImage but no reflection. Only
                // mirrored files require this lossless, in-memory conversion.
                var mirrored = new TransformedBitmap(image, new ScaleTransform(-1, 1));
                mirrored.Freeze();
                using (var output = new MemoryStream())
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(mirrored));
                    encoder.Save(output);
                    output.Position = 0;
                    return Load(output, 0, 0, Rotation.Rotate0);
                }
            }
            catch (InvalidDataException) { throw; }
            catch (OutOfMemoryException) { throw new InvalidDataException("内存不足，请选择分辨率较低的图片。"); }
            catch (Exception)
            {
                if (webp) throw new InvalidDataException("系统无法解码这张 WebP 图片，请改用 PNG 或 JPEG。");
                throw Invalid();
            }
        }

        static BitmapImage Load(Stream input, int width, int height, Rotation rotation)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = width;
            image.DecodePixelHeight = height;
            image.Rotation = rotation;
            image.StreamSource = input;
            image.EndInit();
            image.Freeze();
            return image;
        }

        static InvalidDataException Invalid()
        {
            return new InvalidDataException("图片内容损坏或不完整，请重新选择。");
        }

        static bool Tag(byte[] b, int offset, string text)
        {
            if (offset < 0 || offset > b.Length - text.Length) return false;
            for (int i = 0; i < text.Length; i++)
                if (b[offset + i] != text[i]) return false;
            return true;
        }

        static int U16(byte[] b, int p, bool little)
        {
            return little ? b[p] | b[p + 1] << 8 : b[p] << 8 | b[p + 1];
        }

        static uint U32(byte[] b, int p, bool little)
        {
            uint a = (uint)U16(b, p, little), c = (uint)U16(b, p + 2, little);
            return little ? a | (c << 16) : (a << 16) | c;
        }

        // Orientation is a single SHORT in TIFF IFD0. Ignore malformed
        // optional metadata and never follow thumbnail or nested IFD offsets.
        static int Exif(byte[] b, int p, int end)
        {
            if (end - p >= 6 && Tag(b, p, "Exif\0\0")) p += 6;
            if (end - p < 10) return 1;
            bool le = Tag(b, p, "II");
            if ((!le && !Tag(b, p, "MM")) || U16(b, p + 2, le) != 42) return 1;
            uint offset = U32(b, p + 4, le);
            if (offset < 8 || offset > end - p - 2) return 1;
            int entry = p + (int)offset;
            int count = U16(b, entry, le);
            entry += 2;
            for (int i = 0; i < count && entry <= end - 12; i++, entry += 12)
            {
                if (U16(b, entry, le) != 274 || U16(b, entry + 2, le) != 3 || U32(b, entry + 4, le) != 1) continue;
                int value = U16(b, entry + 8, le);
                return value >= 1 && value <= 8 ? value : 1;
            }
            return 1;
        }

        static void JpegHeader(byte[] b, ref int w, ref int h, ref int orientation)
        {
            int p = 2;
            while (p < b.Length - 3 && b[p] == 255)
            {
                while (p < b.Length && b[p] == 255) p++;
                if (p > b.Length - 3) throw Invalid();
                int marker = b[p++];
                if (marker == 218) break;
                int size = U16(b, p, false);
                if (size < 2 || size > b.Length - p) throw Invalid();
                if (marker == 225 && size >= 8 && Tag(b, p + 2, "Exif\0\0"))
                    orientation = Exif(b, p + 2, p + size);
                if (marker >= 192 && marker <= 207 && marker != 196 && marker != 200 && marker != 204)
                {
                    if (size < 8 || w != 0) throw Invalid();
                    h = U16(b, p + 3, false);
                    w = U16(b, p + 5, false);
                }
                p += size;
            }
            for (int i = b.Length - 1; i > p; i--)
                if (b[i] == 217 && b[i - 1] == 255) return;
            throw Invalid();
        }

        static void PngHeader(byte[] b, ref int w, ref int h, ref int orientation)
        {
            if (b.Length < 45 || U32(b, 8, false) != 13 || !Tag(b, 12, "IHDR")) throw Invalid();
            w = (int)U32(b, 16, false);
            h = (int)U32(b, 20, false);
            for (int p = 33; p <= b.Length - 12; )
            {
                uint size = U32(b, p, false);
                if (size > b.Length - p - 12) throw Invalid();
                if (Tag(b, p + 4, "IEND") && size == 0) return;
                if (Tag(b, p + 4, "eXIf")) orientation = Exif(b, p + 8, p + 8 + (int)size);
                p += 12 + (int)size;
            }
            throw Invalid();
        }

        static void BmpHeader(byte[] b, ref int w, ref int h)
        {
            if (b.Length < 26 || U32(b, 2, true) > b.Length || U32(b, 10, true) >= b.Length) throw Invalid();
            uint header = U32(b, 14, true);
            if (header == 12)
            {
                w = U16(b, 18, true);
                h = U16(b, 20, true);
            }
            else
            {
                if (header < 40 || header > b.Length - 14) throw Invalid();
                w = (int)U32(b, 18, true);
                h = (int)U32(b, 22, true);
                if (h == int.MinValue) throw Invalid();
                if (h < 0) h = -h;
            }
        }

        static void WebpHeader(byte[] b, ref int w, ref int h, ref int orientation)
        {
            if (U32(b, 4, true) != b.Length - 8) throw Invalid();
            for (int p = 12; p <= b.Length - 8; )
            {
                uint size = U32(b, p + 4, true);
                if (size > b.Length - p - 8) throw Invalid();
                int start = p + 8;
                if (Tag(b, p, "EXIF")) orientation = Exif(b, start, start + (int)size);
                if (w == 0 && Tag(b, p, "VP8X") && size >= 10)
                {
                    w = 1 + U16(b, start + 4, true) + (b[start + 6] << 16);
                    h = 1 + U16(b, start + 7, true) + (b[start + 9] << 16);
                }
                else if (w == 0 && Tag(b, p, "VP8 ") && size >= 10)
                {
                    w = U16(b, start + 6, true) & 16383;
                    h = U16(b, start + 8, true) & 16383;
                }
                else if (w == 0 && Tag(b, p, "VP8L") && size >= 5 && b[start] == 47)
                {
                    uint dims = U32(b, start + 1, true);
                    w = 1 + (int)(dims & 16383);
                    h = 1 + (int)((dims >> 14) & 16383);
                }
                p = start + (int)size + (int)(size & 1);
            }
        }
    }
}
