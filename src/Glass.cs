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
        private enum Result { Disabled, Frost, Acrylic, Blur, NotReady, NoComposition, HighContrast, Unsupported, Failed }

        // DWMWA_SYSTEMBACKDROP_TYPE is available starting with Windows 11 22H2.
        internal static bool SystemBackdrop { get { return PlatformSupport.Build >= 22621; } }

        // Windows 10 offers discrete compositor effects, not a blur radius.
        // Leave the tint to the WPF surface so its opacity remains independent.
        internal static int WidgetMode(int frost) { return frost <= 0 ? 0 : frost <= 50 ? 1 : 2; }
        internal static int AccentState(int mode, bool moving)
        {
            if (mode == 0) return 0;
            if (PlatformSupport.Build < 17134 || (PlatformSupport.IsWindows10 && (mode == 1 || moving))) return 3;
            return 4;
        }

        internal static bool ApplyWidget(Window window, int frost)
        {
            Result status = Set(window, WidgetMode(frost), 0);
            return status == Result.Disabled || status == Result.Blur || status == Result.Frost || status == Result.Acrylic;
        }

        // Adjacent MINI tiles move via SetWindowPos, so only the window being
        // dragged receives WM_ENTERSIZEMOVE / WM_EXITSIZEMOVE.
        internal static void MoveWithOwner(Window window, bool moving)
        {
            Watcher watcher;
            if (PlatformSupport.IsWindows10 && window != null && Watchers.TryGetValue(window, out watcher))
                watcher.SetMoving(moving);
        }

        // WindowChrome can restore its own frame margins when a monitor, theme,
        // or window state changes. Reapply after WPF finishes the transition.
        private sealed class Watcher
        {
            private readonly Window window;
            private readonly HwndSource source;
            private readonly HwndSourceHook hook;
            private bool queued, closed;
            internal int Mode, Strength;
            internal bool Moving, UsingAcrylic;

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

            internal void SetMoving(bool moving)
            {
                if (closed || source.IsDisposed || Moving == moving || !PlatformSupport.IsWindows10) return;
                Moving = moving;
                if (!moving) { Schedule(); return; }
                // Keep the text and its background together during a drag.
                // Reapplication on DPI / theme changes must stay lightweight too.
                if (UsingAcrylic) AccentWindow(source.Handle, AccentState(Mode, true), Strength);
            }

            private IntPtr Message(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
            {
                switch (msg)
                {
                    case 0x0231: // WM_ENTERSIZEMOVE
                        SetMoving(true);
                        break;
                    case 0x0232: // WM_EXITSIZEMOVE
                        if (PlatformSupport.IsWindows10) SetMoving(false);
                        else Schedule();
                        break;
                    case 0x02E0: // WM_DPICHANGED
                    case 0x031A: // WM_THEMECHANGED
                    case 0x031E: // WM_DWMCOMPOSITIONCHANGED
                        Schedule();
                        break;
                    case 0x001A: // WM_SETTINGCHANGE / SPI_SETHIGHCONTRAST
                        if (wp.ToInt64() == 0x43) Schedule();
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
            Accent p = new Accent { State = state, Flags = state == 3 && strength > 0 ? 2 : 0,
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
            return SystemBackdrop && DwmSetWindowAttribute(hwnd, Backdrop, ref value, sizeof(int)) >= 0;
        }

        public static string Apply(Window window, int mode, int strength)
        {
            if (window == null) return "不可用 · 未建立窗口";
            switch (Set(window, mode, strength))
            {
                case Result.Disabled: return "已关闭";
                case Result.Acrylic: return mode == 2 ? "系统亚克力" : "已回退至系统亚克力";
                case Result.Frost: return mode == 1 ? "毛玻璃" : PlatformSupport.IsWindows10 ? "亚克力 · Windows 10" : "已回退至毛玻璃";
                case Result.Blur: return "兼容模糊";
                case Result.NotReady: return "不可用 · 窗口未就绪";
                case Result.NoComposition: return "不可用 · 桌面合成已关闭";
                case Result.HighContrast: return "不可用 · 高对比度";
                case Result.Unsupported: return "不可用 · 系统未支持";
                default: return "不可用 · 请检查系统透明效果";
            }
        }

        private static Result Set(Window window, int mode, int strength)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                var source = HwndSource.FromHwnd(hwnd);
                if (source == null || source.CompositionTarget == null || window.AllowsTransparency)
                    return Result.NotReady;
                var watcher = Watchers.GetValue(window, delegate(Window w) { return new Watcher(w, source); });
                watcher.Mode = mode;
                watcher.Strength = strength;
                watcher.UsingAcrylic = false;
                bool composition;
                if (DwmIsCompositionEnabled(out composition) < 0 || !composition)
                    return Result.NoComposition;
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                var margins = new Margins(-1);
                if (mode == 0 || SystemParameters.HighContrast)
                {
                    AccentWindow(hwnd, 0, 0);
                    SetBackdrop(hwnd, 1);
                    if (DwmExtendFrameIntoClientArea(hwnd, ref margins) < 0) return Result.Unsupported;
                    return mode == 0 ? Result.Disabled : Result.HighContrast;
                }
                if (mode == 2 && SystemBackdrop)
                {
                    AccentWindow(hwnd, 0, 0);
                    if (DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0 && SetBackdrop(hwnd, 3)) return Result.Acrylic;
                }
                SetBackdrop(hwnd, 1);
                // Unlike the system backdrop, legacy acrylic needs the extended
                // frame removed. With -1 WPF otherwise composites onto solid white.
                var clientOnly = new Margins(0);
                if (DwmExtendFrameIntoClientArea(hwnd, ref clientOnly) >= 0)
                {
                    int state = AccentState(mode, watcher.Moving);
                    if (AccentWindow(hwnd, state, strength))
                    {
                        watcher.UsingAcrylic = state == 4;
                        return state == 3 ? Result.Blur : Result.Frost;
                    }
                    if (PlatformSupport.IsWindows10 && state == 4 && AccentWindow(hwnd, 3, strength)) return Result.Blur;
                }
                if (DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0 && mode != 2 && SetBackdrop(hwnd, 3))
                    return Result.Acrylic;
                return Result.Unsupported;
            }
            catch (Exception) { return Result.Failed; }
        }
    }
}
