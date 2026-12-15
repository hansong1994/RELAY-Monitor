using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Pixels = System.Drawing.Rectangle;

namespace Relay
{
    // Only the button owns a hit-testable window. The glass/telemetry window
    // stays transparent to input and Explorer retains all its native buttons.
    internal sealed class TaskbarLauncher : IDisposable
    {
        private const string Title = "RELAY · 开始按钮";
        private const double MinimumStrip = 84, Gutter = 8, Epsilon = .0000001;
        private HwndSource source;
        private LaunchButton button;
        private readonly Action invoke;
        private readonly Action<double, bool> drag;
        internal Pixels Bounds { get; private set; }

        internal TaskbarLauncher(Action invoke, Action<double, bool> drag = null)
        {
            this.invoke = invoke;
            this.drag = drag;
        }

        internal static int Fraction(double center, int left, int width)
        {
            if (width <= 0) return -1;
            return (int)Math.Round(10000 * Math.Max(0, Math.Min(1, (center - left) / width)));
        }

        // Converting integral pixel edges back to DIP can turn an exact
        // 84 DIP column into 83.99999999999999. Keep the same tolerance at
        // candidate selection and at the final split, including at 125/150%.
        private static bool FitsStrip(Taskbar.Space slot) { return slot.Width >= MinimumStrip - Epsilon; }
        private static void KeepStrip(List<Taskbar.Space> output, Taskbar.Space slot)
        {
            if (!FitsStrip(slot)) return;
            if (slot.Width < MinimumStrip) slot.Left = slot.Right - MinimumStrip;
            output.Add(slot);
        }

        // Input intervals are measured in DIP with an 8 DIP inset on each end.
        // The returned button is physical, while the remaining intervals still
        // use DIP for the strip, contour mask and source sampling limits.
        internal static Pixels Allocate(List<Taskbar.Space> input, Pixels tray, double dpi,
                                        bool show, bool readings, int position, Taskbar.Space? start,
                                        Taskbar.Space? search, out List<Taskbar.Space> remaining, out string status,
                                        int inset = 0)
        {
            remaining = null;
            status = "正在定位任务栏";
            if (input == null) return Pixels.Empty;
            remaining = new List<Taskbar.Space>(input.Count);
            int room = 0;
            foreach (var slot in input) if (FitsStrip(slot)) room++;
            int margin = (int)Math.Ceiling(Math.Max(4 * dpi, .11 * tray.Height));
            int side = Math.Min((int)Math.Round(36 * dpi), tray.Height - 2 * margin);
            // The classic "small buttons" band is only 30 DIP tall. Keep
            // the same gutter and hit box as the rendered, scaled icon.
            double minimumSide = PlatformSupport.IsWindows10 ? 20 : 24;
            bool free = position == 3, right = position == 2, byStart = position == 0 && start.HasValue;
            bool besideSearch = byStart && search.HasValue &&
                search.Value.Right > start.Value.Right && search.Value.Left <= start.Value.Right + 8;
            status = byStart ? "开始徽标右侧暂无安全空位" : "正在等待任务栏空位";
            int chosen = -1;
            int shift = (int)Math.Round(Math.Max(0, Math.Min(inset, 600)) * dpi);
            // A free target refers to the button center on the complete tray,
            // not to an index in a mutable list of gaps between shell icons.
            int target = (int)Math.Round(tray.Width * (Math.Max(0, Math.Min(inset, 10000)) / 10000d) - side * .5);
            int closest = int.MaxValue;
            Pixels placement = Pixels.Empty;
            for (int n = 0; n < input.Count && show && side >= minimumSide * dpi; n++)
            {
                int i = right ? input.Count - n - 1 : n;
                var slot = input[i];
                // Only accept gaps on the requested side of the real Windows
                // Start button. The start/search group may itself be centered.
                if (byStart && slot.Left < start.Value.Right) continue;
                bool adjacent = byStart && Math.Abs(slot.Left - Gutter - start.Value.Right) * dpi < .51;
                // A native empty 44 DIP cell still fits a 36 DIP square with
                // four DIP of clearance on either side of its rounded corners.
                double extra = adjacent || slot.Width * dpi < side - Epsilon ? 4 : 0;
                int first = (int)Math.Ceiling((slot.Left - extra) * dpi - .0001);
                int last = (int)Math.Floor((slot.Right + extra) * dpi + .0001) - side;
                if (first < 0 || last + side > tray.Width || last < first) continue;
                int origin = right ? last : first;
                int x = free ? Math.Max(first, Math.Min(last, target)) :
                    right ? Math.Max(first, last - shift) : Math.Min(last, first + shift);
                // If this is the strip's last usable gap, snap to the closest
                // pixel that still leaves a full column on at least one side.
                if (readings && room == 1 && FitsStrip(slot))
                {
                    int before = (int)Math.Floor((slot.Right - Gutter - MinimumStrip) * dpi + Epsilon) - side;
                    int after = (int)Math.Ceiling((slot.Left + Gutter + MinimumStrip) * dpi - Epsilon);
                    if (x > before && x < after)
                    {
                        if (before < first && after > last) continue;
                        x = after > last || (before >= first && x - before <= after - x) ? before : after;
                    }
                }
                if (free && Math.Abs(target - x) >= closest) continue;
                chosen = i;
                placement = new Pixels(tray.Left + x, tray.Top + (tray.Height - side) / 2, side, side);
                if (free)
                {
                    closest = Math.Abs(target - x);
                    status = closest == 0 ? "自由定位" : "自由定位 · 已吸附到最近空位";
                    if (closest == 0) break;
                    continue;
                }
                status = right ? "空闲区靠右" : position == 1 ? "空闲区靠左" :
                    !byStart ? "未定位开始徽标，已用左侧空位" :
                    adjacent ? (x == origin ? "紧邻 Windows 开始徽标右侧" : "开始徽标右侧空位") :
                    besideSearch ? "已避让系统搜索，位于右侧最近空位" : "已避让原生按钮，位于右侧最近空位";
                if (Math.Abs(x - origin) != shift)
                    status += " · 已限位 " + Math.Round(Math.Abs(x - origin) / dpi) + " DIP";
                break;
            }
            // Preserve left-to-right ordering even when allocating from the right.
            for (int i = 0; i < input.Count; i++)
            {
                var slot = input[i];
                if (i == chosen)
                {
                    var leading = new Taskbar.Space(slot.Left, (placement.Left - tray.Left) / dpi - Gutter);
                    KeepStrip(remaining, leading);
                    slot.Left = (placement.Right - tray.Left) / dpi + Gutter;
                }
                KeepStrip(remaining, slot);
            }
            return placement;
        }

        private void Create(Pixels rect)
        {
            var p = new HwndSourceParameters(Title);
            p.WindowStyle = unchecked((int)0x80000000);
            p.ExtendedWindowStyle = 0x08000088; // NOACTIVATE, TOOLWINDOW, TOPMOST
            p.UsesPerPixelOpacity = true;
            p.SetPosition(rect.X, rect.Y);
            p.SetSize(rect.Width, rect.Height);
            source = new HwndSource(p);
            source.SizeToContent = SizeToContent.Manual;
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
            source.AddHook(Message);
            button = new LaunchButton(drag);
            button.Click += Click;
            source.RootVisual = button;
        }

        internal void Place(Pixels rect, IntPtr tray, IntPtr glass, bool topEdge)
        {
            if (rect.IsEmpty) { Hide(); return; }
            if (source != null && (source.IsDisposed || Cloaked(source.Handle))) Dispose();
            if (source == null) Create(rect);
            IntPtr window = source.Handle;
            bool moving = Bounds != rect;
            if (moving)
            {
                if (button.IsMouseCaptured && !button.Dragging) button.ReleaseMouseCapture();
                ToolTipService.SetPlacement(button, topEdge ? PlacementMode.Bottom : PlacementMode.Top);
            }
            if (moving || !IsWindowVisible(window) || IsIconic(window) || Behind(window, tray, glass))
            {
                if (IsIconic(window)) ShowWindow(window, 4);
                if (!SetWindowPos(window, new IntPtr(-1), rect.X, rect.Y, rect.Width, rect.Height, 0x0050))
                {
                    Hide(); return;
                }
            }
            Bounds = rect;
        }

        private static bool Cloaked(IntPtr window)
        {
            int flags;
            return DwmGetWindowAttribute(window, 14, out flags, 4) == 0 && flags != 0;
        }

        private static bool Behind(IntPtr window, IntPtr tray, IntPtr glass)
        {
            for (int i = 0; i < 32; i++)
            {
                window = GetWindow(window, 3);
                if (window == IntPtr.Zero) break;
                if (window == tray || window == glass) return true;
            }
            return false;
        }

        private static IntPtr Message(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            // Let the menu take focus on click. The button never steals it.
            if (message == 0x21) { handled = true; return new IntPtr(3); }
            if (message == 0x112 && (w.ToInt64() & 0xfff0) == 0xf020) handled = true;
            return IntPtr.Zero;
        }

        private void Click(object sender, RoutedEventArgs e)
        {
            if (!Bounds.IsEmpty) invoke();
        }

        internal void Hide()
        {
            Bounds = Pixels.Empty;
            if (source == null || source.IsDisposed) return;
            if (button != null && button.IsMouseCaptured) button.ReleaseMouseCapture();
            if (IsWindowVisible(source.Handle)) ShowWindow(source.Handle, 0);
        }

        public void Dispose()
        {
            Hide();
            if (button != null) button.Click -= Click;
            if (source != null) source.Dispose();
            source = null; button = null;
        }

        internal sealed class LaunchButton : Button
        {
            private static readonly Brush Normal = Paint(0xffffe128);
            private static readonly Brush Hover = Paint(0xffffed64);
            private static readonly Brush Pressed = Paint(0xffefc913);
            private static readonly Brush Ink = Paint(0xff17191b);
            private static readonly Pen Edge = Outline(0xd024231b, 1);
            private static readonly Pen Glint = Outline(0xbfffffe6, 1);
            private static readonly Pen Shade = Outline(0x4c704b00, 1.2);
            private readonly Action<double, bool> drag;
            private Point pressedAt;
            private double centerAtPress, thresholdX, thresholdY;
            private bool tracking;
            internal bool Dragging { get; private set; }

            private static Brush Paint(uint c)
            {
                var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c));
                b.Freeze(); return b;
            }
            private static Pen Outline(uint c, double width)
            {
                var pen = new Pen(Paint(c), width);
                pen.Freeze(); return pen;
            }

            internal LaunchButton(Action<double, bool> drag = null)
            {
                this.drag = drag;
                Style = null; OverridesDefaultStyle = true; Template = null;
                Focusable = false; IsTabStop = false; Cursor = Cursors.Hand;
                ToolTip = drag == null ? "RELAY 开始菜单" : "RELAY 开始菜单\n按住并左右拖动可调整位置";
                ToolTipService.SetInitialShowDelay(this, 480);
                AutomationProperties.SetName(this, "RELAY 开始菜单");
            }

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                // ButtonBase captures the mouse and preserves normal click and
                // automation semantics until the pointer crosses the threshold.
                base.OnMouseLeftButtonDown(e);
                if (drag == null || !IsMouseCaptured) return;
                pressedAt = PointToScreen(e.GetPosition(this));
                centerAtPress = PointToScreen(new Point(ActualWidth / 2, ActualHeight / 2)).X;
                var dpi = VisualTreeHelper.GetDpi(this);
                thresholdX = SystemParameters.MinimumHorizontalDragDistance * dpi.DpiScaleX;
                thresholdY = SystemParameters.MinimumVerticalDragDistance * dpi.DpiScaleY;
                tracking = true;
            }

            private double Track(MouseEventArgs e)
            {
                // The HWND follows the pointer, so don't accumulate local deltas.
                Vector distance = PointToScreen(e.GetPosition(this)) - pressedAt;
                if (!Dragging && (Math.Abs(distance.X) > thresholdX || Math.Abs(distance.Y) > thresholdY))
                {
                    Dragging = true;
                    Cursor = Cursors.SizeWE;
                    InvalidateVisual();
                }
                return centerAtPress + distance.X;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!tracking || !IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                double center = Track(e);
                if (Dragging) { e.Handled = true; drag(center, false); }
            }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if (tracking && IsMouseCaptured)
                {
                    double center = Track(e);
                    tracking = false;
                    if (Dragging)
                    {
                        // Don't pass this release to ButtonBase: a drop inside
                        // the newly moved button must never invoke the menu.
                        e.Handled = true;
                        ResetGesture();
                        ReleaseMouseCapture();
                        drag(center, true);
                        return;
                    }
                }
                base.OnMouseLeftButtonUp(e);
            }

            private void ResetGesture()
            {
                tracking = Dragging = false;
                Cursor = Cursors.Hand;
                InvalidateVisual();
            }

            protected override void OnLostMouseCapture(MouseEventArgs e)
            {
                base.OnLostMouseCapture(e);
                if (!tracking || IsMouseCaptured) return;
                bool cancel = Dragging;
                ResetGesture();
                if (cancel) drag(double.NaN, false);
            }

            protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
            {
                base.OnPropertyChanged(e);
                if (e.Property == IsMouseOverProperty || e.Property == IsPressedProperty) InvalidateVisual();
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (ActualWidth <= 0 || ActualHeight <= 0) return;
                dc.PushTransform(new ScaleTransform(ActualWidth / 36, ActualHeight / 36));
                Face(dc, IsMouseOver, IsPressed || Dragging);
                dc.Pop();
            }

            internal static void Face(DrawingContext dc, bool hover, bool pressed)
            {
                var box = new Rect(.5, .5, 35, 35);
                dc.DrawRoundedRectangle(pressed ? Pressed : hover ? Hover : Normal, Edge, box, 7, 7);
                dc.DrawLine(pressed ? Shade : Glint, new Point(7, 1.55), new Point(29, 1.55));
                dc.DrawLine(Shade, new Point(7, 34.25), new Point(29, 34.25));
                var mark = LogoIcon.Mark;
                Rect bounds = mark.Bounds;
                double scale = (pressed ? 23.5 : hover ? 26 : 25) / Math.Max(bounds.Width, bounds.Height);
                double x = 18 - (bounds.Left + bounds.Width * .5) * scale;
                double y = (pressed ? 18.5 : 17.8) - (bounds.Top + bounds.Height * .5) * scale;
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
                dc.DrawGeometry(Ink, null, mark);
                dc.Pop();
            }
        }

        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    }
}
