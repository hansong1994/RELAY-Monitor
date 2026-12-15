using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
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
        internal enum TileKind { Combined, Weather, Notes }

        private Extras weatherTile, noteTile;
        private Window noteWindow;
        internal Window NoteWindow { get { return noteWindow; } }

        internal void SyncExtras()
        {
            bool visible = !closed && IsLoaded && IsVisible && WindowState != WindowState.Minimized;
            if (noteWindow != null && (!visible || !settings.MiniNote)) noteWindow.Close();
            SyncTile(ref weatherTile, TileKind.Weather, visible);
            SyncTile(ref noteTile, TileKind.Notes, visible);
        }

        private void SyncTile(ref Extras tile, TileKind kind, bool visible)
        {
            if (closed || ExtraTiles.BlockHeight(settings, kind) == 0)
            {
                if (tile != null) tile.Close();
                return;
            }
            if (!visible)
            {
                if (tile != null && tile.IsVisible) tile.Hide();
                return;
            }
            if (tile == null) tile = new Extras(this, kind);
            tile.Configure();
            tile.Place();
        }

        private void StartTileDrag(TileKind kind, MouseButtonEventArgs e)
        {
            var tile = kind == TileKind.Weather ? weatherTile : noteTile;
            if (closed || tile == null || e.LeftButton != MouseButtonState.Pressed) return;
            e.Handled = true;
            tile.MoveCard();
        }

        private static Rect WorkArea(Screen screen)
        {
            var r = screen.WorkingArea;
            return new Rect(r.Left, r.Top, r.Width, r.Height);
        }

        // Only the first placement and an explicit reset use MINI as an anchor.
        private Rect DefaultTile(TileKind kind)
        {
            var source = PresentationSource.FromVisual(this) as HwndSource;
            Bounds r;
            if (source == null || source.CompositionTarget == null || !GetWindowRect(source.Handle, out r))
                return Rect.Empty;
            var work = WorkArea(Screen.FromHandle(source.Handle));
            var mini = new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            double scale = source.CompositionTarget.TransformToDevice.M11;
            int total = ExtraTiles.BlockHeight(settings);
            var stack = ExtrasBounds(work, mini, total, scale);
            // If there isn't enough space beside MINI, keep the grips accessible.
            if (stack.IsEmpty || stack.Width < Math.Floor(ExtraTiles.TileWidth * scale))
                stack = FitTile(work, new Point(work.Left, work.Top), total, scale);
            if (stack.IsEmpty) return Rect.Empty;
            Point anchor = stack.TopLeft;
            int top = ExtraTiles.BlockHeight(settings, TileKind.Weather);
            if (kind == TileKind.Notes && top > 0) anchor.Y += (top + ExtraTiles.Gap) * scale;
            var target = FitTile(work, anchor, ExtraTiles.BlockHeight(settings, kind), scale);
            bool weather = kind == TileKind.Weather;
            double? x = weather ? settings.NoteX : settings.WeatherX;
            double? y = weather ? settings.NoteY : settings.WeatherY;
            int otherHeight = ExtraTiles.BlockHeight(settings, weather ? TileKind.Notes : TileKind.Weather);
            if (otherHeight == 0 || !x.HasValue || !y.HasValue) return target;
            var other = new Point(x.Value, y.Value);
            if (!work.Contains(other)) return target;
            return AvoidOverlap(work, target, FitTile(work, other, otherHeight, scale), mini, scale);
        }

        // A newly enabled or reset card can land on a card placed earlier.
        // Only adjust the new one. Never rearrange a user's manual placement.
        internal static Rect AvoidOverlap(Rect work, Rect target, Rect other, Rect mini, double scale)
        {
            if (!target.IntersectsWith(other)) return target;
            double gap = Math.Round(ExtraTiles.Gap * scale);
            foreach (var point in new[] {
                new Point(target.Left, other.Bottom + gap), new Point(target.Left, other.Top - gap - target.Height),
                new Point(other.Left - gap - target.Width, target.Top), new Point(other.Right + gap, target.Top),
                work.TopLeft, new Point(work.Right - target.Width, work.Top),
                new Point(work.Left, work.Bottom - target.Height), new Point(work.Right - target.Width, work.Bottom - target.Height)
            })
            {
                var trial = new Rect(point, target.Size);
                if (work.Contains(trial) && !trial.IntersectsWith(other) && !trial.IntersectsWith(mini)) return trial;
            }
            return target;
        }

        internal static Rect FitTile(Rect work, Point anchor, double height, double scale)
        {
            if (height <= 0 || scale <= 0 || work.IsEmpty || work.Width < 1 || work.Height < 1)
                return Rect.Empty;
            double factor = Math.Min(scale, Math.Min(work.Width / ExtraTiles.TileWidth, work.Height / height));
            double w = Math.Max(1, Math.Round(ExtraTiles.TileWidth * factor));
            double h = Math.Max(1, Math.Round(height * factor));
            double x = Math.Max(work.Left, Math.Min(work.Right - w, Math.Round(anchor.X)));
            double y = Math.Max(work.Top, Math.Min(work.Bottom - h, Math.Round(anchor.Y)));
            return new Rect(x, y, w, h);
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
            readonly TileKind kind;
            bool dragging, pending;
            readonly DesktopLayer layer;
            readonly ExtraTiles tiles;
            readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Background);
            int currentBlur = -1;
            bool fallback;

            internal Extras(Mini mini, TileKind kind)
            {
                host = mini;
                this.kind = kind;
                Title = kind == TileKind.Weather ? "RELAY · 天气卡片" : "RELAY · 便笺卡片";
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
                tiles = new ExtraTiles(host.settings, host, kind);
                Content = new Viewbox { Child = tiles, Stretch = Stretch.Fill };
                Width = ExtraTiles.TileWidth;
                Height = ExtraTiles.BlockHeight(host.settings, kind);
                Left = host.Left;
                Top = host.Top;
                tick.Tick += delegate { tiles.Refresh(); Schedule(); };
                IsVisibleChanged += delegate { Schedule(); };
                SourceInitialized += delegate {
                    HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(DisplayChanged);
                    Glass.Apply(this, 0, 0);
                    Paint();
                };
                Loaded += delegate { Place(); };
                Closed += delegate {
                    tick.Stop();
                    if (host.weatherTile == this) host.weatherTile = null;
                    if (host.noteTile == this) host.noteTile = null;
                };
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
                if (kind != TileKind.Weather || !IsVisible || !(p.MiniClock || p.MiniWeather || p.MiniDate)) return;
                var now = DateTime.Now;
                int delay = p.MiniClock ? 1010 - now.Millisecond : p.MiniWeather ? 2000 :
                    60010 - now.Second * 1000 - now.Millisecond;
                tick.Interval = TimeSpan.FromMilliseconds(Math.Max(20, delay));
                tick.Start();
            }

            [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(System.Drawing.Point point, uint flags);
            [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

            Rect OnScreen(Screen screen, Point anchor)
            {
                var work = WorkArea(screen);
                var point = new System.Drawing.Point((int)(work.Left + work.Width / 2), (int)(work.Top + work.Height / 2));
                uint x, y;
                double dpi = GetDpiForMonitor(MonitorFromPoint(point, 2), 0, out x, out y) == 0 && x > 0 ? x / 96.0 : 1;
                return FitTile(work, anchor, ExtraTiles.BlockHeight(host.settings, kind), dpi);
            }

            void Remember(Rect target)
            {
                var p = host.settings;
                if (kind == TileKind.Weather) { p.WeatherX = target.Left; p.WeatherY = target.Top; }
                else { p.NoteX = target.Left; p.NoteY = target.Top; }
                host.changed();
            }

            internal void MoveCard()
            {
                if (dragging || !IsVisible || Mouse.LeftButton != MouseButtonState.Pressed) return;
                dragging = true;
                try { DragMove(); }
                finally { dragging = false; }
                SaveDrop();
            }

            internal void SaveDrop()
            {
                var handle = new WindowInteropHelper(this).Handle;
                Bounds r;
                if (!IsVisible || !GetWindowRect(handle, out r)) return;
                var target = OnScreen(Screen.FromHandle(handle), new Point(r.Left, r.Top));
                if (ApplyBounds(target)) Remember(target);
            }

            IntPtr DisplayChanged(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
            {
                // Apply after WPF has processed the monitor, work area or DPI change.
                if ((msg == 0x7e || msg == 0x1a || msg == 0x2e0) && !pending && !dragging)
                {
                    pending = true;
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                        pending = false;
                        if (IsVisible && !host.closed) Place();
                    }));
                }
                return IntPtr.Zero;
            }

            internal void Place()
            {
                if (dragging) return;
                var p = host.settings;
                double? x = kind == TileKind.Weather ? p.WeatherX : p.NoteX;
                double? y = kind == TileKind.Weather ? p.WeatherY : p.NoteY;
                bool saved = x >= int.MinValue && x <= int.MaxValue && y >= int.MinValue && y <= int.MaxValue;
                var target = saved ? OnScreen(Screen.FromPoint(new System.Drawing.Point((int)x.Value, (int)y.Value)),
                    new Point(x.Value, y.Value)) : host.DefaultTile(kind);
                if (!ApplyBounds(target)) return;
                // Keep saved coordinates when a monitor is temporarily disconnected.
                if (!saved) Remember(target);
                if (!IsVisible) Show();
            }

            bool ApplyBounds(Rect target)
            {
                if (target.IsEmpty) return false;
                var handle = new WindowInteropHelper(this).EnsureHandle();
                Bounds r;
                if (GetWindowRect(handle, out r) && r.Left == target.Left && r.Top == target.Top &&
                    r.Right == target.Right && r.Bottom == target.Bottom) return true;
                return SetWindowPos(handle, IntPtr.Zero, (int)target.X, (int)target.Y,
                    (int)target.Width, (int)target.Height, 0x214);
            }
        }
    }
}
