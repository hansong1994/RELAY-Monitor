using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace Relay
{
    internal sealed partial class Mini
    {
        private Extras extras;
        private Window noteWindow;
        internal Window ExtrasWindow { get { return extras; } }
        internal Window NoteWindow { get { return noteWindow; } }

        // Keep the existing MINI HWND and its refraction crop exactly the same
        // size. The weather clock and notes share one non-activating surface.
        internal void SyncExtras()
        {
            bool visible = !closed && IsLoaded && IsVisible && WindowState != WindowState.Minimized;
            if (noteWindow != null && (!visible || !settings.MiniNote)) noteWindow.Close();
            if (closed || ExtraTiles.BlockHeight(settings) == 0)
            {
                if (extras != null) extras.Close();
                return;
            }
            if (!visible)
            {
                if (extras != null && extras.IsVisible) extras.Hide();
                return;
            }
            if (extras == null) extras = new Extras(this);
            extras.Configure();
            PlaceExtras();
        }

        private void PlaceExtras()
        {
            if (extras == null || closed || !IsVisible || WindowState == WindowState.Minimized) return;
            var source = PresentationSource.FromVisual(this) as HwndSource;
            Bounds r;
            if (source == null || source.CompositionTarget == null || !GetWindowRect(source.Handle, out r)) return;
            var screen = Screen.FromHandle(source.Handle).WorkingArea;
            var area = new Rect(screen.Left, screen.Top, screen.Width, screen.Height);
            var mini = new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            double scale = source.CompositionTarget.TransformToDevice.M11;
            var box = ExtrasBounds(area, mini, ExtraTiles.BlockHeight(settings), scale);
            if (box.IsEmpty)
            {
                if (extras.IsVisible) extras.Hide();
                return;
            }
            extras.Place(box);
        }

        // All coordinates are physical screen pixels, including negative
        // coordinates on displays to the left or above the primary monitor.
        internal static Rect ExtrasBounds(Rect work, Rect mini, double height, double scale)
        {
            if (height <= 0 || scale <= 0 || work.IsEmpty || mini.IsEmpty) return Rect.Empty;
            double gap = Math.Round(10 * scale);
            double w = ExtraTiles.TileWidth * scale, h = height * scale;
            double side = Math.Min(1, work.Height / h), end = Math.Min(1, work.Width / w);
            double left = Math.Min(side, (mini.Left - gap - work.Left) / w);
            double right = Math.Min(side, (work.Right - mini.Right - gap) / w);
            double below = Math.Min(end, (work.Bottom - mini.Bottom - gap) / h);
            double above = Math.Min(end, (mini.Top - gap - work.Top) / h);
            double fit = Math.Max(Math.Max(left, right), Math.Max(below, above));
            if (fit <= 0) return Rect.Empty;
            int width = (int)Math.Floor(w * fit), size = (int)Math.Floor(h * fit);
            if (width < 1 || size < 1) return Rect.Empty;
            double x = mini.Right - width, y = mini.Top;
            if (fit == left) x = mini.Left - gap - width;
            else if (fit == right) x = mini.Right + gap;
            else if (fit == below) y = mini.Bottom + gap;
            else y = mini.Top - size - gap;
            x = Math.Max(work.Left, Math.Min(work.Right - width, x));
            y = Math.Max(work.Top, Math.Min(work.Bottom - size, y));
            return new Rect(x, y, width, size);
        }

        private sealed class Extras : Window
        {
            readonly Mini host;
            readonly DesktopLayer layer;
            readonly ExtraTiles tiles;
            readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Background);
            int currentBlur = -1;
            bool fallback;

            internal Extras(Mini mini)
            {
                host = mini;
                Title = "RELAY · 桌面小工具";
                ResizeMode = ResizeMode.NoResize;
                WindowStyle = WindowStyle.None;
                WindowStartupLocation = WindowStartupLocation.Manual;
                ShowInTaskbar = ShowActivated = false;
                Topmost = host.settings.WidgetPin;
                Background = Brushes.Transparent;
                UseLayoutRounding = true;
                WindowChrome.SetWindowChrome(this, new WindowChrome {
                    GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(0),
                    CaptionHeight = 0, CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
                });
                layer = new DesktopLayer(this, Topmost);
                tiles = new ExtraTiles(host.settings, host);
                Content = new Viewbox { Child = tiles, Stretch = Stretch.Fill };
                Width = ExtraTiles.TileWidth;
                Height = ExtraTiles.BlockHeight(host.settings);
                Left = host.Left;
                Top = host.Top;
                tick.Tick += delegate { tiles.Refresh(); Schedule(); };
                IsVisibleChanged += delegate { Schedule(); };
                SourceInitialized += delegate { Glass.Apply(this, 0, 0); Paint(); };
                Loaded += delegate { host.PlaceExtras(); };
                Closed += delegate { tick.Stop(); host.extras = null; };
            }

            internal void SetPin(bool pinned)
            {
                Topmost = pinned;
                layer.Pin(pinned);
            }

            internal void SetBase(Color color) { tiles.Tint.Color = color; }
            internal void RefreshNote() { tiles.RefreshNote(); }

            internal void Configure()
            {
                tiles.Configure(host.paper.Color);
                if (new WindowInteropHelper(this).Handle != IntPtr.Zero) Paint();
                Schedule();
            }

            void Paint()
            {
                if (currentBlur != host.frost)
                {
                    currentBlur = host.frost;
                    if (fallback && !PlatformSupport.IsWindows10) Glass.Apply(this, 0, 0);
                    fallback = !WidgetBlur.Apply(this, currentBlur);
                    if (fallback && !PlatformSupport.IsWindows10) Glass.Apply(this, currentBlur > 0 ? 1 : 0, 24);
                }
                if (SystemParameters.HighContrast || (PlatformSupport.IsWindows10 && fallback)) tiles.Tint.Opacity = 1;
            }

            // Use wall time, not the performance read interval. No timer is
            // needed when the only visible tool is the note.
            void Schedule()
            {
                var p = host.settings;
                tick.Stop();
                if (!IsVisible || !(p.MiniClock || p.MiniWeather || p.MiniDate)) return;
                var now = DateTime.Now;
                int delay = p.MiniClock ? 1010 - now.Millisecond : p.MiniWeather ? 2000 :
                    60010 - now.Second * 1000 - now.Millisecond;
                tick.Interval = TimeSpan.FromMilliseconds(Math.Max(20, delay));
                tick.Start();
            }

            internal void Place(Rect target)
            {
                var helper = new WindowInteropHelper(this);
                IntPtr handle = helper.Handle;
                if (handle == IntPtr.Zero) handle = helper.EnsureHandle();
                Bounds r;
                if (!GetWindowRect(handle, out r) || r.Left != target.Left || r.Top != target.Top ||
                    r.Right != target.Right || r.Bottom != target.Bottom)
                    SetWindowPos(handle, IntPtr.Zero, (int)target.X, (int)target.Y,
                        (int)target.Width, (int)target.Height, 0x214);
                if (!IsVisible) Show();
            }
        }
    }
}
