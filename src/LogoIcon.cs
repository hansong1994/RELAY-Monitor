using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Icon = System.Drawing.Icon;

namespace Relay
{
    internal static class LogoIcon
    {
        internal static readonly Geometry Mark = ReadMark();

        static Geometry ReadMark()
        {
            var svg = new XmlDocument { XmlResolver = null };
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Endfield.svg"))
                svg.Load(stream);
            var geometry = Geometry.Parse(svg.DocumentElement.FirstChild.Attributes["d"].Value);
            geometry.Freeze();
            return geometry;
        }

        internal static double Luminance(Color color)
        {
            // WPF's scRGB components are linear, unlike the sRGB byte values.
            return .2126 * color.ScR + .7152 * color.ScG + .0722 * color.ScB;
        }

        internal static Icon Create(Color ink)
        {
            int n = Math.Max(16, Math.Min(128, System.Windows.Forms.SystemInformation.SmallIconSize.Width));
            Color dark = Color.FromRgb(12, 14, 16), light = Color.FromRgb(250, 251, 252);
            double brightness = Luminance(ink) + .05;
            Color backdrop = brightness / (Luminance(dark) + .05) >= (Luminance(light) + .05) / brightness
                ? dark : light;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(backdrop), null, new Rect(0, 0, n, n), n * .15, n * .15);
                Rect box = Mark.Bounds;
                double scale = .9 * n / Math.Max(box.Width, box.Height);
                double x = (n - box.Width * scale) * .5 - box.Left * scale;
                double y = (n - box.Height * scale) * .5 - box.Top * scale;
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
                dc.DrawGeometry(new SolidColorBrush(ink), null, Mark);
                dc.Pop();
            }
            var bitmap = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                // One PNG-backed ICO entry at the current Windows tray size.
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)1);
                writer.Write((byte)n);
                writer.Write((byte)n);
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(0);
                writer.Write(22);
                png.Save(stream);
                stream.Position = 14;
                writer.Write((int)stream.Length - 22);
                stream.Position = 0;
                // Clone the decoded native handle. This also avoids the .NET
                // Framework ToBitmap path that interprets small PNGs as DIBs.
                using (var icon = new Icon(stream, n, n))
                using (var view = Icon.FromHandle(icon.Handle))
                    return (Icon)view.Clone();
            }
        }
    }
}
