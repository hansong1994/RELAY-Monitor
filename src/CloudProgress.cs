using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Relay
{
    // Optional fallback for a visible NetEase main player. Called on a worker,
    // only when the media session doesn't publish a usable timeline.
    internal static class CloudProgress
    {
        const string Host = "OrpheusBrowserHost";
        const int PixelLimit = 10 * 1024 * 1024;

        internal static double Read()
        {
            try
            {
                IntPtr window = IntPtr.Zero;
                for (int i = 0; i < 8; i++)
                {
                    window = FindWindowEx(IntPtr.Zero, window, Host, null);
                    if (window == IntPtr.Zero) break;
                    uint pid;
                    if (GetWindowThreadProcessId(window, out pid) == 0 || !Visible(window, pid)) continue;
                    Rect area;
                    if (!GetClientRect(window, out area)) continue;
                    int w = area.Right, h = area.Bottom;
                    double dpi = GetDpiForWindow(window) / 96d;
                    if (dpi < 1 || dpi > 5 || w < 760 * dpi || h < 460 * dpi ||
                        w > 7680 || h > 5120 || (long)w * h > PixelLimit) continue;
                    if (!IsPlayer(pid)) continue;
                    return Sample(window, pid, w, h, dpi);
                }
            }
            catch (Exception) { /* Closing, inaccessible or unsupported player. */ }
            return -1;
        }

        static bool Visible(IntPtr h, uint expected)
        {
            uint actual; int cloaked;
            return expected != 0 && GetWindowThreadProcessId(h, out actual) != 0 && actual == expected &&
                IsWindowVisible(h) && !IsIconic(h) && !IsHungAppWindow(h) &&
                DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked == 0;
        }

        static bool IsPlayer(uint pid)
        {
            IntPtr process = OpenProcess(0x1000, false, pid); // QUERY_LIMITED_INFORMATION
            if (process == IntPtr.Zero) return false;
            try
            {
                int capacity = 1024;
                var name = new StringBuilder(capacity);
                return QueryFullProcessImageName(process, 0, name, ref capacity) &&
                    name.ToString().EndsWith(@"\cloudmusic.exe", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseHandle(process); }
        }

        static double Sample(IntPtr window, uint pid, int width, int height, double scale)
        {
            // PrintWindow expects a client-sized destination. Use a top-down
            // memory DIB with a narrow GDI clipping region at the seek track.
            // No screen DC, desktop copy, or image persists between samples.
            int radius = (int)Math.Ceiling(2.25 * scale);
            int y = height - (int)Math.Round(82 * scale) - radius;
            int rows = radius * 2 + 1;
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return -1;
            IntPtr bitmap = IntPtr.Zero, original = IntPtr.Zero;
            int[] band = null;
            try
            {
                var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
                IntPtr pixels;
                bitmap = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
                if (bitmap == IntPtr.Zero || pixels == IntPtr.Zero) return -1;
                original = SelectObject(dc, bitmap);
                if (original == IntPtr.Zero || original == new IntPtr(-1) ||
                    IntersectClipRect(dc, 0, y, width, y + rows) < 2) return -1;
                pixels = IntPtr.Add(pixels, y * width * 4);
                band = new int[width * rows];
                Marshal.Copy(band, 0, pixels, band.Length);
                if (!Visible(window, pid) || !PrintWindow(window, dc, 3) || !GdiFlush()) return -1;
                Rect current;
                if (!Visible(window, pid) || !GetClientRect(window, out current) ||
                    current.Right != width || current.Bottom != height) return -1;
                Marshal.Copy(pixels, band, 0, band.Length);
                return Measure(band, width, rows, scale);
            }
            finally
            {
                if (band != null) Array.Clear(band, 0, band.Length);
                if (original != IntPtr.Zero && original != new IntPtr(-1)) SelectObject(dc, original);
                DeleteDC(dc);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            }
        }

        static bool Red(int rgb)
        {
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            return r > 176 && r - g > 50 && r - b > 32 && Math.Abs(g - b) < 72;
        }

        static double Measure(int[] band, int width, int rows, double scale)
        {
            // The chorus marker can interrupt the filled bar for 5 px at 150% DPI.
            int gap = (int)Math.Ceiling(5 * scale);
            int minimum = Math.Max(4, (int)Math.Ceiling(3 * scale));
            int[] ends = new int[rows];
            for (int y = 0; y < rows; y++)
            {
                int row = y * width, end = 0, hits = 0;
                // Only a dense red run anchored at the left border qualifies.
                // Ignore small rendering seams and any detached knob or icons.
                for (int x = 0; x < width && x <= end + (hits == 0 ? 2 : gap); x++)
                    if (Red(band[row + x])) { end = x + 1; hits++; }
                if (hits >= minimum && hits * 10 >= end * 9) ends[y] = end;
            }
            int mid = rows / 2;
            if (ends[mid] == 0 || (ends[0] > 0 && ends[rows - 1] > 0)) return -1;
            int first = mid, last = mid, tolerance = (int)Math.Ceiling(3 * scale);
            while (first > 0 && ends[first-1] > 0 && Math.Abs(ends[first-1] - ends[mid]) <= tolerance) first--;
            while (last+1 < rows && ends[last+1] > 0 && Math.Abs(ends[last+1] - ends[mid]) <= tolerance) last++;
            int count = last - first + 1;
            if (count < Math.Max(2, (int)Math.Floor(1.5 * scale))) return -1;
            Array.Sort(ends, first, count);
            return ends[first + (count - 1) / 2] / (double)width;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo
        {
            public int Size, Width, Height;
            public ushort Planes, Bits;
            public int Compression, ImageSize, Xppm, Yppm, Used, Important, Color;
        }
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr root, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect rect);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder name, ref int count);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint mode, out IntPtr data, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern int IntersectClipRect(IntPtr dc, int l, int t, int r, int b);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    }
}
