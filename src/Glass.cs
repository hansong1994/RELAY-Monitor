using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Relay
{
    internal static class Glass
    {
        private const int Backdrop = 38;
        private const int AccentPolicy = 19;
        private static readonly ConditionalWeakTable<Window, Watcher> Watchers = new ConditionalWeakTable<Window, Watcher>();

        // WindowChrome can restore its own frame margins when a monitor, theme,
        // or window state changes. Reapply after WPF finishes the transition.
        private sealed class Watcher
        {
            private readonly Window window;
            private readonly HwndSource source;
            private readonly HwndSourceHook hook;
            private bool queued, closed;
            internal int Mode, Strength;
            internal bool UsingAccent;

            internal Watcher(Window owner, HwndSource hwndSource)
            {
                window = owner;
                source = hwndSource;
                hook = Message;
                source.AddHook(hook);
                window.StateChanged += StateChanged;
                window.Closed += Closed;
            }

            private void StateChanged(object sender, EventArgs args) { Schedule(); }
            private void Closed(object sender, EventArgs args)
            {
                closed = true;
                window.Closed -= Closed;
                window.StateChanged -= StateChanged;
                if (!source.IsDisposed) source.RemoveHook(hook);
                Watchers.Remove(window);
            }

            private IntPtr Message(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
            {
                switch (msg)
                {
                    case 0x0231: // WM_ENTERSIZEMOVE
                        // Windows 10's acrylic stalls on interactive move/resize.
                        if (UsingAccent && Environment.OSVersion.Version.Build < 22000)
                            AccentWindow(hwnd, 2, Math.Max(Strength, 72));
                        break;
                    case 0x0232: // WM_EXITSIZEMOVE
                    case 0x02E0: // WM_DPICHANGED
                    case 0x031A: // WM_THEMECHANGED
                    case 0x031E: // WM_DWMCOMPOSITIONCHANGED
                        Schedule();
                        break;
                }
                return IntPtr.Zero;
            }

            private void Schedule()
            {
                if (queued || closed || Mode == 0 || window.Dispatcher.HasShutdownStarted) return;
                queued = true;
                window.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(delegate
                {
                    if (!closed && !source.IsDisposed && window.WindowState != WindowState.Minimized && Mode != 0)
                        Apply(window, Mode, Strength);
                    queued = false;
                }));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Margins
        {
            public int Left, Right, Top, Bottom;
            public Margins(int size) { Left = Right = Top = Bottom = size; }
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Accent { public int State, Flags; public uint Color; public int Animation; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Attribute { public int Type; public IntPtr Data, Size; }

        [DllImport("user32.dll")]
        private static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref Attribute data);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int type, ref int value, int size);
        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
        [DllImport("dwmapi.dll")]
        private static extern int DwmIsCompositionEnabled(out bool enabled);

        private static bool AccentWindow(IntPtr hwnd, int state, int strength)
        {
            // The policy expects ABGR. Zero alpha disables acrylic even with state 4.
            uint alpha = (uint)Math.Max(1, Math.Round(Math.Max(0, Math.Min(100, strength)) * 2.55));
            Accent p = new Accent { State = state, Flags = 0,
                Color = state == 0 ? 0u : (alpha << 24) | 0x00f9faf8u };
            Attribute data = new Attribute { Type = AccentPolicy, Size = new IntPtr(Marshal.SizeOf(p)) };
            data.Data = Marshal.AllocHGlobal(data.Size);
            try
            {
                Marshal.StructureToPtr(p, data.Data, false);
                return SetWindowCompositionAttribute(hwnd, ref data);
            }
            catch (EntryPointNotFoundException) { return false; }
            finally { Marshal.FreeHGlobal(data.Data); }
        }

        private static bool SetBackdrop(IntPtr hwnd, int value)
        {
            return DwmSetWindowAttribute(hwnd, Backdrop, ref value, sizeof(int)) >= 0;
        }

        public static string Apply(Window window, int mode, int strength)
        {
            if (window == null) return "不可用 · 未建立窗口";
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                var source = HwndSource.FromHwnd(hwnd);
                if (source == null || source.CompositionTarget == null || window.AllowsTransparency)
                    return "不可用 · 窗口未就绪";
                var watcher = Watchers.GetValue(window, delegate(Window w) { return new Watcher(w, source); });
                watcher.Mode = mode;
                watcher.Strength = strength;
                watcher.UsingAccent = false;
                bool composition;
                if (DwmIsCompositionEnabled(out composition) < 0 || !composition)
                    return "不可用 · 桌面合成已关闭";
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                var margins = new Margins(-1);
                if (mode == 0 || SystemParameters.HighContrast)
                {
                    AccentWindow(hwnd, 0, 0);
                    SetBackdrop(hwnd, 1);
                    DwmExtendFrameIntoClientArea(hwnd, ref margins);
                    return mode == 0 ? "已关闭" : "不可用 · 高对比度";
                }
                if (mode == 2)
                {
                    AccentWindow(hwnd, 0, 0);
                    if (DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0 && SetBackdrop(hwnd, 3)) return "系统亚克力";
                }
                SetBackdrop(hwnd, 1);
                // Unlike the system backdrop, legacy acrylic needs the extended
                // frame removed. With -1 WPF otherwise composites onto solid white.
                var clientOnly = new Margins(0);
                if (DwmExtendFrameIntoClientArea(hwnd, ref clientOnly) >= 0)
                {
                    bool legacy = Environment.OSVersion.Version.Build < 17134;
                    if (AccentWindow(hwnd, legacy ? 3 : 4, strength))
                    {
                        watcher.UsingAccent = true;
                        if (legacy) return "兼容模糊";
                        return mode == 1 ? "毛玻璃" : "已回退至毛玻璃";
                    }
                }
                if (DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0 && mode != 2 && SetBackdrop(hwnd, 3))
                    return "已回退至系统亚克力";
                return "不可用 · 系统未支持";
            }
            catch (Exception) { return "不可用 · 请检查系统透明效果"; }
        }
    }
}
