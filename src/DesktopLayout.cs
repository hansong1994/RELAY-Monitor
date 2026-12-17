using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace Relay
{
    // One snapshot per layout pass. All coordinates, including the MINI's,
    // are virtual-desktop pixels. No monitor handles or device IDs are saved.
    internal sealed class DesktopLayout
    {
        internal sealed class Display
        {
            internal readonly Rect Bounds, Work;
            internal readonly int Dpi;
            internal double Scale { get { return Dpi / 96d; } }
            internal Display(Rect bounds, Rect work, int dpi)
            {
                Bounds = bounds;
                Work = Rect.Intersect(work, bounds);
                Dpi = dpi;
            }

            internal bool Contains(Point point)
            {
                return point.X >= Bounds.Left && point.X < Bounds.Right &&
                       point.Y >= Bounds.Top && point.Y < Bounds.Bottom;
            }

            internal string Signature
            {
                get { return string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4}",
                    Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, Dpi); }
            }
        }

        private readonly Display[] displays;
        internal readonly string Key;

        internal DesktopLayout(params Display[] screens)
        {
            // Windows puts the primary display at (0,0). Neither enumeration
            // order nor a taskbar moving/resizing should create a new layout.
            displays = screens.OrderByDescending(s => s.Bounds.X == 0 && s.Bounds.Y == 0)
                .ThenBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToArray();
            Key = string.Join(";", displays.Select(s => s.Signature));
        }

        // Pairs in MINI / weather / notes order. Keep the six legacy fields
        // intact, even if we upgrade while the user's usual screen is absent.
        internal int?[] Read(Prefs p)
        {
            int?[] stored;
            if (p.DesktopLayouts.TryGetValue(Key, out stored)) return (int?[])stored.Clone();
            var points = new int?[6];
            if (p.WidgetX.HasValue && p.WidgetY.HasValue)
            {
                foreach (var screen in displays)
                {
                    var pos = new Point(Math.Round(p.WidgetX.Value * screen.Scale), Math.Round(p.WidgetY.Value * screen.Scale));
                    if (!screen.Contains(pos)) continue;
                    Set(points, 0, pos);
                    break;
                }
            }
            Import(points, 1, p.WeatherX, p.WeatherY);
            Import(points, 2, p.NoteX, p.NoteY);
            return points;
        }

        private void Import(int?[] points, int index, double? x, double? y)
        {
            if (!x.HasValue || !y.HasValue) return;
            var point = new Point(Math.Round(x.Value), Math.Round(y.Value));
            if (displays.Any(s => s.Contains(point))) Set(points, index, point);
        }

        private static void Set(int?[] points, int index, Point point)
        {
            points[index * 2] = (int)point.X;
            points[index * 2 + 1] = (int)point.Y;
        }

        internal void Reset(Prefs p, int index)
        {
            var points = Read(p);
            if (index < 0) Array.Clear(points, 0, points.Length);
            else Array.Clear(points, index * 2, 2);
            p.DesktopLayouts[Key] = points;
        }

        // A window straddling a seam belongs to the display with most of
        // its surface, even if its top-left corner is on a different display.
        internal void Drop(int?[] points, int index, Rect window)
        {
            var screen = displays.OrderByDescending(s => {
                var part = Rect.Intersect(s.Bounds, window);
                return part.IsEmpty ? 0 : part.Width * part.Height;
            }).ThenBy(s => (s.Bounds.TopLeft - window.TopLeft).LengthSquared).First();
            Set(points, index, new Point(Math.Max(screen.Work.Left, Math.Min(screen.Work.Right - 1, window.X)),
                Math.Max(screen.Work.Top, Math.Min(screen.Work.Bottom - 1, window.Y))));
        }

        private Display Locate(int?[] points, int index)
        {
            if (points[index * 2] == null || points[index * 2 + 1] == null) return null;
            Point point = Anchor(points, index);
            return displays.FirstOrDefault(s => s.Contains(point));
        }

        private static Point Anchor(int?[] points, int index)
        {
            return new Point(points[index * 2].Value, points[index * 2 + 1].Value);
        }

        internal Display MiniDisplay(int?[] points) { return Locate(points, 0) ?? displays[0]; }

        internal Rect[] Arrange(Prefs p, int?[] points, int height, int last)
        {
            var main = MiniDisplay(points);
            double scale = main.Scale;
            Rect work = main.Work;
            double w = Math.Round(Mini.ArtWidth * scale), h = Math.Round(height * scale);
            var origin = Locate(points, 0) != null ? Anchor(points, 0)
                : new Point(work.Right - w - Math.Round(26 * scale), work.Top + Math.Round(32 * scale));
            var mini = new Rect(Math.Max(work.Left, Math.Min(work.Right - w, origin.X)),
                Math.Max(work.Top, Math.Min(work.Bottom - h, origin.Y)), w, h);
            var stack = Mini.ExtrasBounds(work, mini, Mini.ExtraTiles.BlockHeight(p), scale);
            var start = stack.IsEmpty ? work.TopLeft : stack.TopLeft;
            var goals = new[] { mini, Rect.Empty, Rect.Empty };
            var owners = new[] { main, main, main };
            for (int i = 1; i < 3; i++)
            {
                int size = Mini.ExtraTiles.BlockHeight(p, (Mini.TileKind)i);
                if (size == 0) continue;
                var saved = Locate(points, i);
                var display = owners[i] = saved ?? main;
                goals[i] = Mini.FitTile(display.Work, saved == null ? start : Anchor(points, i), size, display.Scale);
                start.Y += Math.Round((size + Mini.ExtraTiles.Gap) * scale);
            }
            foreach (var display in owners.Distinct())
            {
                var group = new[] { Rect.Empty, Rect.Empty, Rect.Empty };
                for (int i = 0; i < 3; i++) if (owners[i] == display) group[i] = goals[i];
                var packed = DesktopPacking.Arrange(display.Work, group, last, display.Scale);
                for (int i = 0; i < 3; i++) if (owners[i] == display) goals[i] = packed[i];
            }
            return goals;
        }

        // Do not make a temporary work-area change, e.g. a taller taskbar or
        // an expanding MINI, overwrite a manually placed neighbour's anchor.
        internal bool Remember(Prefs p, int?[] points, Rect[] placed, int moved)
        {
            int?[] old;
            bool known = p.DesktopLayouts.TryGetValue(Key, out old);
            for (int i = 0; i < 3; i++)
                if (!placed[i].IsEmpty && (!known || i == moved || Locate(points, i) == null))
                    Set(points, i, placed[i].TopLeft);
            if (known && old.SequenceEqual(points)) return false;
            p.DesktopLayouts[Key] = points;
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Box
        {
            public int Left, Top, Right, Bottom;
            public Rect Area { get { return new Rect(Left, Top, Math.Max(0, Right - Left), Math.Max(0, Bottom - Top)); } }
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Info { public int Size; public Box Bounds, Work; public uint Flags; }
        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref Info info);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        internal static DesktopLayout Current()
        {
            var list = new List<Display>();
            bool complete = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr handle, IntPtr dc, IntPtr rect, IntPtr data) {
                var info = new Info { Size = Marshal.SizeOf(typeof(Info)) };
                uint x, y;
                if (!GetMonitorInfo(handle, ref info) || GetDpiForMonitor(handle, 0, out x, out y) != 0 || x == 0) return false;
                var display = new Display(info.Bounds.Area, info.Work.Area, (int)x);
                if (display.Work.Width < 1 || display.Work.Height < 1) return false;
                list.Add(display);
                return true;
            }, IntPtr.Zero);
            if (!complete || !list.Any(s => s.Bounds.X == 0 && s.Bounds.Y == 0)) return null;
            return new DesktopLayout(list.ToArray());
        }
    }
}
