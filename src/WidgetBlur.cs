using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace Relay
{
    // WPF's redirection surface is below a DesktopWindowTarget on the same HWND.
    // Place the composited backdrop on a separate non-activating surface immediately
    // behind the widget instead. No snapshots, capture APIs, or per-frame copies.
    internal static class WidgetBlur
    {
        private static readonly ConditionalWeakTable<Window, Layer> Layers = new ConditionalWeakTable<Window, Layer>();

        // The Windows host backdrop is already blurred. Mix its contribution with
        // the unobstructed desktop independently of the WPF surface's tint opacity.
        public static bool Apply(Window window, int strength)
        {
            if (window == null || !window.CheckAccess()) return false;
            // Windows 10 has no DWMWA_USE_HOSTBACKDROPBRUSH for Win32 windows.
            // Apply an accent directly to the WPF HWND. Do this for zero too:
            // live refraction and minimized menus must release the old effect.
            if (PlatformSupport.IsWindows10) return Glass.ApplyWidget(window, strength);
            Layer layer = null;
            try
            {
                if (!Layers.TryGetValue(window, out layer))
                {
                    if (strength <= 0) return true;
                    IntPtr hwnd = new WindowInteropHelper(window).Handle;
                    if (hwnd == IntPtr.Zero || !PlatformSupport.IsWindows11 || SystemParameters.HighContrast)
                        return false;
                    layer = new Layer(window, hwnd);
                    layer.Attach();
                    Layers.Add(window, layer);
                }
                layer.Set(Math.Max(0, Math.Min(100, strength)));
                return true;
            }
            catch (Exception)
            {
                if (layer != null) layer.Dispose();
                return false;
            }
        }

        public static void Sync(Window window)
        {
            Layer layer;
            if (window != null && Layers.TryGetValue(window, out layer)) layer.Refresh(true);
        }

        private sealed class Layer : IDisposable
        {
            private readonly Window window;
            private readonly IntPtr host;
            private readonly HwndSourceHook hook;
            private readonly DispatcherTimer check;
            private HwndSource source;
            private IntPtr handle;
            private Compositor compositor;
            private DesktopWindowTarget target;
            private SpriteVisual sprite;
            private CompositionBackdropBrush backdrop;
            private int strength, width, height, dpi;
            private bool busy, disposed, pending;
            [ThreadStatic] private static DispatcherQueueController controller;

            internal Layer(Window w, IntPtr hwnd)
            {
                window = w;
                host = hwnd;
                hook = OnMessage;
                check = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher);
                check.Interval = TimeSpan.FromMilliseconds(1200);
                check.Tick += Check;
            }

            internal void Attach()
            {
                if (DispatcherQueue.GetForCurrentThread() == null)
                {
                    IntPtr ptr;
                    var options = new QueueOptions { Size = 12, Thread = 2, Apartment = 2 };
                    Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out ptr));
                    try { controller = (DispatcherQueueController)Marshal.GetObjectForIUnknown(ptr); }
                    finally { Marshal.Release(ptr); }
                }
                // WS_EX_NOACTIVATE | NOREDIRECTIONBITMAP | TOOLWINDOW | TRANSPARENT.
                handle = CreateWindowEx(0x082000A0, "Static", "Relay Widget Backdrop", unchecked((int)0x80000000),
                    0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (handle == IntPtr.Zero) throw new InvalidOperationException();
                int enabled = 1;
                Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(handle, 17, ref enabled, 4));
                DwmSetWindowAttribute(handle, 33, ref enabled, 4); // region supplies the corners
                Marshal.ThrowExceptionForHR(DwmExtendFrameIntoClientArea(handle, new int[] { -1, -1, -1, -1 }));
                compositor = new Compositor();
                target = ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(handle, false);
                sprite = compositor.CreateSpriteVisual();
                backdrop = compositor.CreateHostBackdropBrush();
                sprite.Brush = backdrop;
                target.Root = sprite;
                source = HwndSource.FromHwnd(host);
                source.AddHook(hook);
                window.IsVisibleChanged += Visible;
                window.Closed += Closed;
                GC.KeepAlive(controller);
            }

            internal void Set(int amount)
            {
                strength = amount;
                sprite.Opacity = amount / 100f;
                Place(false);
            }

            private void Check(object sender, EventArgs e) { Refresh(false); }
            private void Visible(object sender, DependencyPropertyChangedEventArgs args)
            {
                Refresh(true);
                if (window.IsVisible) Later();
            }
            private void Closed(object sender, EventArgs args) { Dispose(); }
            private void Later()
            {
                if (pending || disposed || window.Dispatcher.HasShutdownStarted) return;
                pending = true;
                window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    pending = false;
                    Refresh(true);
                }));
            }

            private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wp, IntPtr lp, ref bool handled)
            {
                if (busy || disposed) return IntPtr.Zero;
                switch (message)
                {
                    case 0x0047: // WM_WINDOWPOSCHANGED includes movement and z-order.
                        Refresh(false);
                        break;
                    case 0x0018: // WM_SHOWWINDOW
                    case 0x0005: // WM_SIZE
                    case 0x007E: // WM_DISPLAYCHANGE
                    case 0x02E0: // WM_DPICHANGED
                    case 0x0232: // WM_EXITSIZEMOVE
                        Later();
                        break;
                    case 0x0002: // WM_DESTROY
                        ShowWindow(handle, 0);
                        break;
                }
                return IntPtr.Zero;
            }

            internal void Refresh(bool region)
            {
                if (busy || disposed) return;
                try { Place(region); }
                catch (Exception) { Dispose(); }
            }

            private void Place(bool region)
            {
                if (busy || disposed) return;
                busy = true;
                try
                {
                    bool active = strength > 0 && window.IsVisible;
                    if (check.IsEnabled != active) check.IsEnabled = active;
                    int cloak;
                    Bounds rect;
                    if (!active || !IsWindowVisible(host) || IsIconic(host) || !GetWindowRect(host, out rect) ||
                        (DwmGetWindowAttribute(host, 14, out cloak, 4) == 0 && cloak != 0))
                    {
                        if (IsWindowVisible(handle)) ShowWindow(handle, 0);
                        return;
                    }
                    int w = rect.R - rect.L, h = rect.B - rect.T;
                    if (w < 1 || h < 1) { ShowWindow(handle, 0); return; }
                    int scale = Math.Max(96, GetDpiForWindow(host));
                    if (width != w || height != h || scale != dpi || region)
                    {
                        width = w; height = h; dpi = scale;
                        sprite.Size = new Vector2(w, h);
                        CopyCorners();
                    }
                    // Mirror the shell ownership used by desktop mode. Never modify
                    // the shell or the widget's own style/owner from this layer.
                    IntPtr shell = GetShellWindow();
                    IntPtr owner = GetWindow(host, 4) == shell ? shell : IntPtr.Zero;
                    if (GetWindow(handle, 4) != owner) SetWindowLongPtr(handle, -8, owner);
                    bool top = (GetWindowLongPtr(host, -20).ToInt64() & 8) != 0;
                    if (top != ((GetWindowLongPtr(handle, -20).ToInt64() & 8) != 0))
                        SetWindowPos(handle, new IntPtr(top ? -1 : -2), 0, 0, 0, 0, 0x0213);
                    Bounds previous;
                    if (!IsWindowVisible(handle) || GetWindow(host, 2) != handle ||
                        !GetWindowRect(handle, out previous) || !previous.Equals(rect))
                        SetWindowPos(handle, host, rect.L, rect.T, w, h, 0x0250);
                }
                finally { busy = false; }
            }

            private void CopyCorners()
            {
                IntPtr shape = CreateRectRgn(0, 0, 0, 0);
                if (shape == IntPtr.Zero) return;
                Bounds bounds;
                if (GetWindowRgn(host, shape) <= 1 || GetRgnBox(shape, out bounds) <= 1 ||
                    Math.Abs(bounds.R - width) > 1 || Math.Abs(bounds.B - height) > 1)
                {
                    DeleteObject(shape);
                    int d = (int)Math.Round(dpi * 28 / 96d);
                    shape = CreateRoundRectRgn(0, 0, width + 1, height + 1, d, d);
                }
                if (shape != IntPtr.Zero && SetWindowRgn(handle, shape, true) == 0) DeleteObject(shape);
            }

            private static void Drop(IDisposable item)
            {
                try { if (item != null) item.Dispose(); }
                catch (Exception) { }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                Layers.Remove(window);
                check.Stop();
                check.Tick -= Check;
                window.Closed -= Closed;
                window.IsVisibleChanged -= Visible;
                if (source != null && !source.IsDisposed) source.RemoveHook(hook);
                if (handle != IntPtr.Zero) ShowWindow(handle, 0);
                Drop(target); Drop(sprite); Drop(backdrop); Drop(compositor);
                if (handle != IntPtr.Zero) DestroyWindow(handle);
                handle = IntPtr.Zero;
            }
        }

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDesktopInterop
        {
            DesktopWindowTarget CreateDesktopWindowTarget(IntPtr hwnd, bool top);
        }
        [StructLayout(LayoutKind.Sequential)] private struct QueueOptions { public int Size, Thread, Apartment; }
        [StructLayout(LayoutKind.Sequential)] private struct Bounds { public int L, T, R, B; }
        [DllImport("coremessaging.dll")] private static extern int CreateDispatcherQueueController(QueueOptions options, out IntPtr result);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int bytes);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int bytes);
        [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, int[] margins);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(int ex, string cls,
            string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int code);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, int flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int key);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int key, IntPtr value);
        [DllImport("user32.dll")] private static extern int GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr shape, bool redraw);
        [DllImport("user32.dll")] private static extern int GetWindowRgn(IntPtr hwnd, IntPtr shape);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] private static extern int GetRgnBox(IntPtr region, out Bounds bounds);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr gdi);
    }
}
