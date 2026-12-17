using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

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
            if (visible) FitLater();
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
        }

        private void StartTileDrag(TileKind kind, MouseButtonEventArgs e)
        {
            var tile = kind == TileKind.Weather ? weatherTile : noteTile;
            if (closed || tile == null || e.LeftButton != MouseButtonState.Pressed) return;
            e.Handled = true;
            DragWindow(tile, (int)kind);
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
                Loaded += delegate { host.FitLater(); };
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

            IntPtr DisplayChanged(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
            {
                host.DisplayMessage(msg);
                return IntPtr.Zero;
            }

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
        }
    }
}
