using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Reading = System.Collections.Generic.KeyValuePair<string, string>;

namespace Relay
{
    // The taskbar, desktop band and both previews use the same type, ink,
    // paired readings and plate. Each host owns its own width cache.
    internal sealed class CompactMetrics
    {
        internal static SolidColorBrush ColorBrush(uint color)
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color));
            brush.Freeze();
            return brush;
        }

        private static readonly SolidColorBrush Signal = ColorBrush(0xffffe338);
        private static readonly SolidColorBrush White = ColorBrush(0xfff4f6f7);
        private static readonly SolidColorBrush Line = ColorBrush(0x58ffffff);
        private static readonly SolidColorBrush Shadow = ColorBrush(0x9904070b);
        private static readonly Color PlateColor = Color.FromRgb(16, 22, 29);
        private static readonly Typeface LabelType = new Typeface(new FontFamily("Bahnschrift, Microsoft YaHei UI, Segoe UI Symbol"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface NumberType = new Typeface(new FontFamily("Bahnschrift, Microsoft YaHei UI, Segoe UI Symbol"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        private static void Shape(DrawingContext dc, Brush color, params Point[] points)
        {
            StreamGeometry g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(points[0], true, true);
                for (int i = 1; i < points.Length; i++) ctx.LineTo(points[i], true, false);
            }
            g.Freeze();
            dc.DrawGeometry(color, null, g);
        }

        internal static void Slash(DrawingContext dc, double x, double y, double w, double h, double angle)
        {
            Shape(dc, Signal, new Point(x + angle, y), new Point(x + w + angle, y), new Point(x + w, y + h), new Point(x, y + h));
        }

        private const double Margins = 24;
        private readonly List<double> sizes = new List<double>();
        private readonly List<Column> cells = new List<Column>();
        private readonly double dpi;
        private readonly int opacity;
        private readonly bool desktop;
        private static readonly HashSet<string> MetricLabels =
            new HashSet<string>(Array.ConvertAll(Metric.All, m => m.Short));

        private sealed class Column
        {
            internal FormattedText Top, Bottom, A, B;
            internal bool Shared;
        }

        private static string Pair(string a, string b)
        {
            if ((a == "CPU" || a == "GPU") && b == a + "温") return a;
            if ((b == "CPU" || b == "GPU") && a == b + "温") return b;
            return null;
        }

        private static bool IsPair(List<Reading> data, int i)
        {
            if (i + 1 >= data.Count) return false;
            string a = data[i].Key, b = data[i + 1].Key;
            return Pair(a, b) != null || (a == "RAM" && b == "DISK") || (a == "↓" && b == "↑");
        }

        // A re-enabled metric goes to the end of the user's list. On the
        // desktop keep both halves at the first selected partner's position
        // without changing the saved order used by the vertical layout.
        private static void Join(List<Reading> rows, string top, string bottom)
        {
            int a = rows.FindIndex(r => r.Key == top), b = rows.FindIndex(r => r.Key == bottom);
            if (a < 0 || b < 0 || a + 1 == b) return;
            int first = Math.Min(a, b);
            var upper = rows[a];
            var lower = rows[b];
            rows.RemoveAt(Math.Max(a, b));
            rows[first] = upper;
            rows.Insert(first + 1, lower);
        }

        internal CompactMetrics(List<Reading> data, bool two, int alpha, double scale,
                                Dictionary<string, double> widths, bool desktop = true)
        {
            dpi = scale;
            opacity = alpha;
            this.desktop = desktop;
            if (desktop)
            {
                data = new List<Reading>(data);
                Join(data, "CPU", "CPU温");
                Join(data, "GPU", "GPU温");
                Join(data, "RAM", "DISK");
                Join(data, "↓", "↑");
            }
            for (int i = 0; i < data.Count;)
            {
                var a = data[i++];
                string name = i < data.Count ? Pair(a.Key, data[i].Key) : null;
                // Do not steal a member of the next pair, or put the first
                // peripheral under a lone performance reading on the desktop.
                bool take = i < data.Count && (name != null || (two && (IsPair(data, i - 1) || !IsPair(data, i))));
                if (desktop && take && MetricLabels.Contains(a.Key) != MetricLabels.Contains(data[i].Key)) take = false;
                var c = new Column { Top = Text(name ?? a.Key, false), A = Text(a.Value, true), Shared = name != null };
                string id = a.Key;
                if (take)
                {
                    var b = data[i++];
                    id += "|" + b.Key;
                    if (!two) c.A = Text(a.Value + "  " + b.Value, true);
                    else
                    {
                        c.Bottom = name == null ? Text(b.Key, false) : null;
                        c.B = Text(b.Value, true);
                    }
                }
                double reserve = id.Contains("DISK") ? 54 : (name != null && !two ? 78 : 35);
                if (desktop)
                {
                    if (id.Contains("DISK")) reserve = 47;
                    if (id.Contains("↓") || id.Contains("↑")) reserve = 52;
                }
                double left = Math.Ceiling(Math.Max(c.Top.Width, c.Bottom == null ? 0 : c.Bottom.Width));
                double right = Math.Ceiling(Math.Max(c.A.Width, c.B == null ? 0 : c.B.Width));
                double old;
                widths.TryGetValue(id, out old);
                double width = Math.Max(old, left + Math.Max(reserve, right) + (desktop ? 14 : 24));
                widths[id] = width;
                sizes.Add(width);
                cells.Add(c);
            }
        }

        internal int Count { get { return cells.Count; } }

        internal double Width(int first, int end)
        {
            double width = Margins;
            for (int i = first; i < end; i++) width += sizes[i];
            return width;
        }

        // Explorer gaps use natural column widths. The desktop takes four
        // columns at 318 DIP, allowing a small squeeze for long readings.
        internal List<int> Breaks(double width)
        {
            int limit = desktop ? Math.Max(1, (int)((width - 16) / 72)) : int.MaxValue;
            double room = (width - Margins) / (desktop ? .84 : 1);
            var starts = new List<int> { 0 };
            double used = 0;
            for (int i = 0; i < Count; i++)
            {
                if (used > 0 && (used + sizes[i] > room || i - starts[starts.Count - 1] >= limit))
                {
                    starts.Add(i);
                    used = 0;
                }
                used += sizes[i];
            }
            starts.Add(Count);
            return starts;
        }

        // One continuous plate and one set of corner accents for the entire
        // desktop widget. Keep related readings together when wrapping.
        internal DrawingImage RenderRows(double width, double rowHeight, out int rows)
        {
            rows = 0;
            if (Count == 0 || width <= Margins || rowHeight <= 10) return null;
            var starts = Breaks(width);
            rows = starts.Count - 1;
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                PaintPlate(dc, width, rowHeight * rows, null);
                for (int row = 0; row < rows; row++)
                {
                    double top = row * rowHeight;
                    if (row > 0)
                        dc.DrawRectangle(Line, null, new Rect(10, top, width - 22, 1 / dpi));
                    dc.PushTransform(new TranslateTransform(0, top));
                    PaintCells(dc, starts[row], starts[row + 1], width, rowHeight);
                    dc.Pop();
                }
            }
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }

        private FormattedText Text(string value, bool numeric)
        {
            return new FormattedText(value ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                numeric ? NumberType : LabelType, numeric ? 13 : 11.5, numeric ? White : Signal, dpi);
        }

        // Keep the numerals opaque even when the user removes the entire tint.
        private void DrawReading(DrawingContext dc, FormattedText text, Point origin, Brush ink)
        {
            if (opacity < 70)
            {
                double d = 1.0 / dpi;
                text.SetForegroundBrush(Shadow);
                dc.DrawText(text, new Point(origin.X, origin.Y + d));
                dc.DrawText(text, new Point(origin.X - d, origin.Y));
                dc.DrawText(text, new Point(origin.X + d, origin.Y));
                dc.DrawText(text, new Point(origin.X, origin.Y - d));
                text.SetForegroundBrush(ink);
            }
            dc.DrawText(text, origin);
        }

        private void PaintPlate(DrawingContext dc, double width, double height, LiquidBar glass)
        {
            if (glass != null)
            {
                glass.Plate(dc, width, height, dpi, opacity);
                double half = height * .5;
                Slash(dc, 7, half - 4.5, 2.7, 9, 3);
                Slash(dc, width - 14, half - 3.5, 1.8, 7, 2);
                Slash(dc, width - 10, half - 3.5, 1.8, 7, 2);
            }
            else
            {
                var backing = new SolidColorBrush(PlateColor) { Opacity = opacity / 100d };
                backing.Freeze();
                // The MINI window already clips the full card to rounded corners.
                if (desktop) dc.DrawRectangle(backing, null, new Rect(0, 0, width, height));
                else Shape(dc, backing, new Point(0, 0), new Point(width - 7, 0), new Point(width, 7),
                    new Point(width, height), new Point(7, height), new Point(0, height - 7));
                if (opacity > 0 && opacity < 100)
                {
                    var edge = ColorBrush(((uint)Math.Min(72, opacity * 3) << 24) | 0xffffff);
                    dc.DrawRectangle(edge, null, new Rect(12, 0, width - 19, 1 / dpi));
                    dc.DrawRectangle(edge, null, new Rect(7, height - 1 / dpi, width - 7, 1 / dpi));
                }
                dc.DrawRectangle(Signal, null, new Rect(0, 0, 3, height - 7));
                dc.DrawRectangle(Signal, null, new Rect(0, 0, 12, 2));
                Slash(dc, width - 12, height - 10, 2, 7, 3);
                Slash(dc, width - 8, height - 10, 2, 7, 3);
            }
        }

        internal void Paint(DrawingContext dc, int first, int end, double width, double height, int page, int pages,
                            LiquidBar glass = null)
        {
            PaintPlate(dc, width, height, glass);
            if (pages > 1)
            {
                double margin = glass == null ? 8 : height * .5;
                double segment = (width - margin * 2 - 5) / pages;
                dc.DrawRectangle(Signal, null, new Rect(margin + page * segment, height - 1, segment, 1));
            }
            PaintCells(dc, first, end, width, height);
        }

        private void PaintCells(DrawingContext dc, int first, int end, double width, double height)
        {
            double left = 10, mid = height / 2, dy = Math.Min(8.5, height / 4);
            double extra = 0, inset = 8;
            if (desktop && end > first)
            {
                // Distribute spare space within this row only.
                double natural = Width(first, end) - Margins;
                double available = width - Margins;
                extra = Math.Max(0, available - natural) / (end - first);
                inset = 4.5 + Math.Max(0, extra - 12) * .5;
                dc.PushTransform(new ScaleTransform(Math.Min(1, available / natural), 1, left, 0));
            }
            for (int i = first; i < end; i++)
            {
                if (i != first) dc.DrawRectangle(Line, null, new Rect(left, 5, 1, height - 10));
                var c = cells[i];
                double y = c.B == null ? mid : mid - dy, right = left + sizes[i] + extra - inset;
                DrawReading(dc, c.Top, new Point(left + inset, (c.Shared ? mid : y) - c.Top.Height / 2), Signal);
                DrawReading(dc, c.A, new Point(right - c.A.Width, y - c.A.Height / 2), White);
                if (c.B != null)
                {
                    if (c.Bottom != null) DrawReading(dc, c.Bottom, new Point(left + inset, mid + dy - c.Bottom.Height / 2), Signal);
                    DrawReading(dc, c.B, new Point(right - c.B.Width, mid + dy - c.B.Height / 2), White);
                }
                left += sizes[i] + extra;
            }
            if (desktop && end > first) dc.Pop();
        }
    }
}
