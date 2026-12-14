using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Icon = System.Drawing.Icon;

namespace Relay
{
    internal static class AppIconArt
    {
        // Include the intermediate Windows scale factors, especially 125% and
        // 175%. Each frame is rendered from the original brush or vector.
        static readonly int[] Sizes = {16,20,24,28,32,36,40,44,48,56,64,80,96,128,256};

        internal static BitmapSource Preview(Brush image, Color logo, Color backdrop, bool transparent, int size)
        {
            if (size < 1 || size > 2048) throw new ArgumentOutOfRangeException("size");
            // WPF can alias fine detail when shrinking a cropped ImageBrush
            // directly to tray size. Supersample photos, leave the vector sharp.
            bool smooth = image != null && size < 96;
            if (smooth) size *= 4;
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                double radius = size * .19;
                if (!transparent)
                    dc.DrawRoundedRectangle(new SolidColorBrush(backdrop), null, new Rect(0, 0, size, size), radius, radius);

                if (image == null)
                {
                    var mark = LogoIcon.Mark;
                    var bounds = mark.Bounds;
                    double scale = size * (transparent ? .96 : .875) / Math.Max(bounds.Width, bounds.Height);
                    double x = size * .5 - (bounds.Left + bounds.Width * .5) * scale;
                    double y = size * .5 - (bounds.Top + bounds.Height * .5) * scale;
                    dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
                    double fg=LogoIcon.Luminance(logo)+.05, bg=LogoIcon.Luminance(backdrop)+.05;
                    Pen rim=null;
                    if(!transparent && Math.Max(fg,bg)<Math.Min(fg,bg)*2.25){
                        rim=new Pen(fg>.23?Brushes.Black:Brushes.White,Math.Max(.72,size*.010)/scale);
                        rim.LineJoin=PenLineJoin.Round;
                    }
                    dc.DrawGeometry(new SolidColorBrush(logo),rim,mark);
                    dc.Pop();
                }
                else
                {
                    // Keep the caller's crop, zoom and alpha intact. Concentric
                    // corners make the border equally wide along the curve.
                    double inset = transparent ? 0 : size / 16.0;
                    double side = size - inset * 2;
                    dc.DrawRoundedRectangle(image, null, new Rect(inset, inset, side, side),
                                            radius - inset, radius - inset);
                }
            }
            var result = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            result.Render(visual);
            result.Freeze();
            if (!smooth) return result;
            var small = new TransformedBitmap(result, new ScaleTransform(.25, .25));
            small.Freeze();
            return small;
        }

        internal static byte[] Encode(Brush image, Color logo, Color backdrop, bool transparent)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)Sizes.Length);
                stream.Position = 6 + 16 * Sizes.Length;
                for (int i = 0; i < Sizes.Length; i++)
                {
                    int size = Sizes[i];
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(Preview(image, logo, backdrop, transparent, size)));
                    int start = (int)stream.Position;
                    png.Save(stream);
                    int end = (int)stream.Position;
                    stream.Position = 6 + 16 * i;
                    byte dimension = size == 256 ? (byte)0 : (byte)size;
                    writer.Write(dimension);
                    writer.Write(dimension);
                    writer.Write((ushort)0);
                    writer.Write((ushort)1);
                    writer.Write((ushort)32);
                    writer.Write(end - start);
                    writer.Write(start);
                    stream.Position = end;
                }
                return stream.ToArray();
            }
        }

        internal static Icon ShellIcon(byte[] ico)
        {
            int size = Math.Max(16, Math.Min(256, System.Windows.Forms.SystemInformation.SmallIconSize.Width));
            // Clone the native HICON so the caller owns it independently of the
            // ICO stream, including on Framework's PNG-backed ToBitmap path.
            using (var stream = new MemoryStream(ico, false))
            using (var source = new Icon(stream, size, size))
            using (var view = Icon.FromHandle(source.Handle))
                return (Icon)view.Clone();
        }
    }
}
