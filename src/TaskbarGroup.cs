using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using Pixels = System.Drawing.Rectangle;

namespace Relay
{
    // HWNDs are ephemeral. Re-enumerate the top-level taskbars after Explorer
    // restarts, hot-plugging or changing Windows' multi-display preference.
    internal static class TaskbarWindows
    {
        const string SecondaryClass = "Shell_SecondaryTrayWnd";
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string name, string title);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string title);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, int flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        internal static bool MultipleDisplays { get { return GetSystemMetrics(80) > 1; } }

        static uint Owner(IntPtr window)
        {
            uint id;
            return window != IntPtr.Zero && GetWindowThreadProcessId(window, out id) != 0 ? id : 0;
        }

        internal static IntPtr Primary()
        {
            var window = FindWindow("Shell_TrayWnd", null);
            uint owner = Owner(window);
            return owner != 0 && owner == Owner(GetShellWindow()) ? window : IntPtr.Zero;
        }

        internal static bool IsTray(IntPtr window)
        {
            if (window == IntPtr.Zero) return false;
            var primary = Primary();
            if (primary == IntPtr.Zero) return false;
            if (window == primary) return true;
            var name = new StringBuilder(64);
            return Owner(window) == Owner(primary) && GetClassName(window, name, name.Capacity) > 0 &&
                name.ToString() == SecondaryClass;
        }

        internal static List<IntPtr> Secondaries()
        {
            var result = new List<IntPtr>();
            IntPtr primary = Primary();
            if (primary == IntPtr.Zero) return result;
            var used = new HashSet<IntPtr> { MonitorFromWindow(primary, 2) };
            var seen = new HashSet<IntPtr>();
            var window = IntPtr.Zero;
            uint pid = Owner(primary);
            while ((window = FindWindowEx(IntPtr.Zero, window, SecondaryClass, null)) != IntPtr.Zero && seen.Add(window))
            {
                if (pid == 0 || Owner(window) != pid || !IsWindowVisible(window)) continue;
                var monitor = MonitorFromWindow(window, 0);
                if (monitor != IntPtr.Zero && used.Add(monitor)) result.Add(window);
            }
            return result;
        }
    }

    internal sealed partial class TaskbarGroup : IDisposable
    {
        readonly ShellGlass material = new ShellGlass();
        readonly Taskbar primary;
        readonly Dictionary<IntPtr, Taskbar> others = new Dictionary<IntPtr, Taskbar>();
        readonly DispatcherTimer watch = new DispatcherTimer(DispatcherPriority.Background);
        Prefs settings;
        int blur;
        List<KeyValuePair<string, string>> data;
        bool disposed;

        internal TaskbarGroup()
        {
            primary = new Taskbar(material, IntPtr.Zero);
            watch.Interval = TimeSpan.FromMilliseconds(1280);
            watch.Tick += Detect;
        }

        internal Pixels LauncherBounds { get { return primary.LauncherBounds; } }
        internal int LauncherFraction { get { return primary.LauncherFraction; } }
        internal string LauncherStatus { get { return primary.LauncherStatus; } }
        internal string Status { get { return primary.Status; } }
        internal string SecondaryStatus
        {
            get
            {
                if (!settings.BarAllScreens) return "只在主屏显示数据和材质。";
                if (!watch.IsEnabled) return "数据条已关闭，任务栏使用系统原样。";
                if (others.Count == 0) return TaskbarWindows.MultipleDisplays ?
                    "未检测到副屏任务栏。请在 Windows 设置中开启多屏任务栏。" :
                    "接入副屏后，自动同步性能数据、等高线和玻璃效果。";
                var states = new List<string>();
                foreach (var other in others.Values) states.Add("副屏 " + (states.Count + 1) + "  ·  " + other.Status);
                return string.Join("\n", states);
            }
        }

        internal void Configure(Prefs p, int radius, Action<Pixels> launcher, Action<int> moved)
        {
            if (disposed) return;
            settings = p;
            blur = radius;
            // The custom launcher stays on the primary display. Native pinned
            // icons are still managed entirely by Windows.
            primary.SetLauncher(launcher != null, launcher, p.LauncherPosition, p.LauncherInset, moved);
            Apply(primary);
            if (p.BarAllScreens && (p.BarOn || p.Style != 0))
            {
                foreach (var other in others.Values) Apply(other);
                if (!watch.IsEnabled) { watch.Start(); Detect(null, EventArgs.Empty); }
            }
            else { watch.Stop(); Clear(); }
        }

        void Apply(Taskbar bar)
        {
            var p = settings;
            bar.SetLiquid(p.Liquid && p.LiquidBar, p.Refraction, p.Edge, p.Dispersion, p.Highlight,
                          p.LiveGlass, p.CenterPower, p.Relief * p.TaskbarContours / 100);
            bar.Configure(p.BarOn, p.Position, p.Offset, p.DoubleRow, p.Opacity, p.Style,
                          p.HideFull, p.GlassTransparency, blur, p.GlassTone, p.TaskbarContours);
        }

        void Detect(object sender, EventArgs args)
        {
            if (disposed || !watch.IsEnabled) return;
            Reconcile(TaskbarWindows.Secondaries());
        }

        void Reconcile(List<IntPtr> current)
        {
            foreach (var key in new List<IntPtr>(others.Keys))
            {
                if (current.Contains(key)) continue;
                others[key].Dispose();
                others.Remove(key);
            }
            foreach (var key in current)
            {
                if (others.ContainsKey(key)) continue;
                var next = new Taskbar(material, key);
                others.Add(key, next);
                Apply(next);
                next.Update(data);
            }
        }

        internal void Update(List<KeyValuePair<string, string>> readings)
        {
            if (disposed) return;
            data = readings;
            primary.Update(readings);
            foreach (var other in others.Values) other.Update(readings);
        }

        void Clear()
        {
            foreach (var other in others.Values) other.Dispose();
            others.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            watch.Stop();
            watch.Tick -= Detect;
            Clear();
            primary.Dispose();
            material.Dispose();
        }
    }
}
