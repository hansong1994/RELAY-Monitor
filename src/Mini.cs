using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace Relay
{
    internal sealed partial class Mini : Window
    {
        internal Action OpenWeather;
        internal const int ArtWidth=318,ArtHeight=92;
        internal const int MaxRows = 8, BatterySlots = 3;
        private const int Header = 36, RowSize = 37;
        private readonly Prefs settings;
        private readonly Action changed;
        private readonly DesktopLayer desktop;
        private readonly LiquidLens lens=new LiquidLens();
        private readonly DockPanel root=new DockPanel();
        private readonly Border scene=new Border{IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        private readonly ImageBrush liveTexture=new ImageBrush{Stretch=Stretch.Fill,TileMode=TileMode.FlipXY};
        private readonly System.Windows.Media.Effects.BlurEffect soft=new System.Windows.Media.Effects.BlurEffect{RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance};
        private SceneFeed feed;
        private bool hasFrame;
        private readonly Contours contours=new Contours();
        private readonly Grid hero=new Grid{Height=ArtHeight, ClipToBounds=true};
        private Button pin;
        private DockPanel controls;
        private bool native;
        internal string MaterialStatus { get; private set; }
        private int HeaderSize { get {return settings.WidgetArt?ArtHeight:Header;} }
        private static readonly FontFamily Ya = new FontFamily("Microsoft YaHei UI");
        private static readonly FontFamily Din = new FontFamily("Bahnschrift, Microsoft YaHei UI");
        private static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        private static readonly Brush Ink = Fixed(0xff1c1e20), Gold = Fixed(0xffffe128), Line = Fixed(0x26191c1f);
        private readonly SolidColorBrush paper = new SolidColorBrush(Color.FromRgb(245, 247, 247));
        private readonly SolidColorBrush ribbon = new SolidColorBrush(Color.FromRgb(19, 21, 22));
        private readonly Row[] rows = new Row[MaxRows + BatterySlots];
        private readonly UniformGrid table = new UniformGrid { Columns = 1, Margin = new Thickness(13, 3, 13, 5) };
        private readonly CompactBand band = new CompactBand();
        private readonly ScrollViewer bandHost = new ScrollViewer {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Focusable = false
        };
        private int workHeight = int.MaxValue;
        private readonly TextBlock counter = Label("", 13, Ink, Din, true);
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly List<KeyValuePair<string, string>> data = new List<KeyValuePair<string, string>>();
        private readonly List<PeripheralBattery> devices = new List<PeripheralBattery>();
        private readonly FrameworkElement pager, empty;
        private readonly Action hideMini;
        private readonly HwndSourceHook hook;
        private int page, pages = 1, count, fixedRows, capacity = MaxRows + BatterySlots, frost=58, transparency=72;
        private int TotalRows { get { return data.Count + devices.Count; } }
        private bool Compact { get { return settings.MiniCompact && TotalRows > 0; } }
        private int TableHeight
        {
            get
            {
                if (Compact)
                {
                    int available = Math.Max(CompactBand.BandHeight, workHeight - HeaderSize);
                    return HeaderSize + Math.Min((int)band.Height, available);
                }
                return HeaderSize + (count == 0 ? 62 : count * RowSize + 8 + (pages > 1 ? 28 : 0));
            }
        }
        private bool queued, moving, closed, paused;

        public Mini(Action showMain, Action hideMini, Action customize,Action settingsClick,Prefs prefs,History history,Artwork artwork,Action save,Brush logoInk)
        {
            this.hideMini = hideMini;settings=prefs;changed=save;
            Title = "RELAY · 迷你监视器";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = prefs.WidgetPin;
            desktop=new DesktopLayer(this,prefs.WidgetPin);
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            FontFamily = Ya;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(0),
                CaptionHeight = 0, CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });
            var area = SystemParameters.WorkArea;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = Math.Min(ArtWidth, area.Width);
            Left = prefs.WidgetX??Math.Max(area.Left, area.Right - Width - 26);
            Top = prefs.WidgetY??(area.Top + 32);
            var frame=new Grid {Background=Brushes.Transparent,ClipToBounds=true};
            Content=frame;
            scene.Background=liveTexture;scene.Effect=soft;
            frame.Children.Add(scene);
            frame.Children.Add(new Border{Background=paper,IsHitTestVisible=false});
            frame.SizeChanged+=delegate{RefreshLive();};
            frame.Children.Add(contours);
            frame.Children.Add(root);
            frame.Children.Add(lens);
            Panel.SetZIndex(contours,1);Panel.SetZIndex(root,2);
            var title = TitleBar(showMain,customize,settingsClick,artwork,logoInk);
            DockPanel.SetDock(title, Dock.Top);
            root.Children.Add(title);
            pager = PageBar();
            DockPanel.SetDock(pager, Dock.Bottom);
            root.Children.Add(pager);
            var content = new Grid();
            root.Children.Add(content);
            empty = Control("＋   选择显示项目", "选择桌面工具显示指标", customize, 164, false);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(empty);
            content.Children.Add(table);
            bandHost.Content = band;
            content.Children.Add(bandHost);
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new Row(history);
                table.Children.Add(rows[i].Root);
            }
            timer.Interval = TimeSpan.FromSeconds(6);
            timer.Tick += delegate { if (!IsMouseOver && !moving) Step(1); };
            hook = WindowMessage;
            SourceInitialized += delegate
            {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                if (source != null) source.AddHook(hook);
                Paint();
            };
            Loaded += delegate { Paint(); FitLater(); SyncExtras(); Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(RefreshLive)); };
            IsVisibleChanged += delegate { RunTimer(); if (IsVisible) {if(IsLoaded)Paint();FitLater();} RefreshLive(); SyncExtras(); };
            StateChanged += delegate { SyncExtras(); };
            LocationChanged += delegate { PlaceExtras(); };
            SizeChanged += delegate { PlaceExtras(); };
            Closed += delegate { closed = true; timer.Stop(); RefreshLive(); SyncExtras(); };
            root.MouseLeftButtonDown += (s,e)=>MoveGroup(e,showMain);
            MouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                if (pages <= 1 || e.Delta == 0) return;
                Step(e.Delta < 0 ? 1 : -1);
                e.Handled = true;
            };
            LayoutRows();
        }

        private void MoveGroup(MouseButtonEventArgs e, Action doubleClick)
        {
            e.Handled = true;
            if (e.ClickCount > 1 && doubleClick != null) { doubleClick(); return; }
            if (e.LeftButton != MouseButtonState.Pressed || moving || closed) return;
            moving = true;
            Glass.MoveWithOwner(extras, true);
            try { DragMove(); }
            finally {
                Glass.MoveWithOwner(extras, false);
                moving = false; settings.WidgetX=Left;settings.WidgetY=Top;changed();FitLater();
            }
        }

        internal void ResetPosition(){
            var area=SystemParameters.WorkArea;
            Left=area.Right-Width-26;Top=area.Top+32;settings.WidgetX=null;settings.WidgetY=null;changed();FitLater();
        }

        internal void SetPin(bool pinned){
            settings.WidgetPin=pinned;
            Topmost=pinned;desktop.Pin(pinned);
            if(extras!=null)extras.SetPin(pinned);
            if(noteWindow!=null)noteWindow.Topmost=pinned;
            ((TextBlock)pin.Content).Foreground=pinned?Gold:Brushes.White;
            pin.ToolTip=pinned?"取消置顶，回到桌面层":"保持在其他窗口上方";changed();
        }

        internal void ChangeArtwork(Artwork image)
        {
            var photo=image.Banner(settings,hero,true);photo.Opacity=.96;
            hero.Background=photo;
        }

        private static void ArtworkOverlay(Grid hero,Brush logoInk)
        {
            RenderOptions.SetBitmapScalingMode(hero,BitmapScalingMode.HighQuality);
            var shade=new LinearGradientBrush();
            shade.StartPoint=new Point(0,.5);shade.EndPoint=new Point(1,.5);
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(226,20,22,23),0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(26,20,22,23),.44));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(30,20,22,23),1));
            hero.Children.Add(new Border{Background=shade});
            var logo=Main.EndfieldLogo(52,logoInk);logo.HorizontalAlignment=HorizontalAlignment.Left;
            logo.Margin=new Thickness(14,0,0,13);
            hero.Children.Add(logo);
            var text=Label("R E L A Y   /   0 1",10,Brushes.White,Din,true);
            text.VerticalAlignment=VerticalAlignment.Bottom;text.Margin=new Thickness(14,0,0,9);
            hero.Children.Add(text);
            hero.Children.Add(new Border{Background=Gold,Height=3,Width=54,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom});
        }

        internal static FrameworkElement Preview(ImageBrush photo,bool pinned,Brush logoInk)
        {
            photo.Opacity=.96;
            var preview=new Grid{Height=ArtHeight,Width=ArtWidth,Background=photo,ClipToBounds=true};
            ArtworkOverlay(preview,logoInk);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(string glyph in new[]{"\uE718","\uE9E9","\uE713","\uE923","\uE8BB"}){
                var cell=Label(glyph,12,pinned&&buttons.Children.Count==0?Gold:Brushes.White,Icons,false);
                cell.HorizontalAlignment=HorizontalAlignment.Center;
                buttons.Children.Add(new Border{Child=cell,Width=27,Height=29});
            }
            preview.Children.Add(new Border{Background=Fixed(0xCE16191A),CornerRadius=new CornerRadius(0,0,0,9),Child=buttons,
                VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right,Height=29,Padding=new Thickness(2,0,3,0)});
            return preview;
        }

        private FrameworkElement TitleBar(Action showMain, Action customize,Action settingsClick,Artwork art,Brush logoInk)
        {
            var head=new Grid{ClipToBounds=true};
            ChangeArtwork(art);
            ArtworkOverlay(hero,logoInk);
            var bar=controls=new DockPanel{Height=Header,Background=ribbon};
            var mark=Main.EndfieldLogo(26,logoInk);mark.Margin=new Thickness(12,0,8,0);
            DockPanel.SetDock(mark,Dock.Left);bar.Children.Add(mark);
            bar.Children.Add(Label("RELAY",16,Brushes.White,Din,true));
            head.Children.Add(bar);head.Children.Add(hero);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            pin=Control("\uE718","置顶",delegate{SetPin(!settings.WidgetPin);},27,true);
            ((TextBlock)pin.Content).Foreground=settings.WidgetPin?Gold:Brushes.White;
            buttons.Children.Add(pin);
            buttons.Children.Add(Control("\uE9E9","选择桌面工具显示指标",customize,27,true));
            buttons.Children.Add(Control("\uE713","桌面工具设置",settingsClick,27,true));
            buttons.Children.Add(Control("\uE923","查看详细面板",showMain,27,true));
            buttons.Children.Add(Control("\uE8BB","隐藏桌面工具",hideMini,27,true));
            var belt=new Border{Background=Fixed(0xCE16191A),CornerRadius=new CornerRadius(0,0,0,9),Child=buttons,
                VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right,Height=29,Padding=new Thickness(2,0,3,0)};
            foreach(Button b in buttons.Children)b.Height=29;
            head.Children.Add(belt);
            return head;
        }
        private FrameworkElement PageBar()
        {
            var lane = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            lane.Children.Add(Control("\uE76B", "上一页", delegate { Step(-1); }, 34, true, true));
            counter.TextAlignment = TextAlignment.Center;
            counter.Width = 60;
            lane.Children.Add(counter);
            lane.Children.Add(Control("\uE76C", "下一页", delegate { Step(1); }, 34, true, true));
            return new Border { Height = 28, BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Line,
                Child = lane, ToolTip = "每 6 秒翻页，悬停暂停，可用滚轮切换" };
        }

        private static Button Control(string glyph, string tip, Action action, double width, bool symbol, bool dark = false)
        {
            var button = new Button
            {
                Content = Label(glyph, symbol ? 12 : 13, dark || !symbol ? Ink : Brushes.White, symbol ? Icons : Ya, !symbol),
                Background = symbol ? Brushes.Transparent : Gold, BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Height = dark ? 27 : symbol ? Header : 32, Width = width, Padding = new Thickness(0),
                Cursor = Cursors.Hand, ToolTip = tip
            };
            AutomationProperties.SetName(button, tip);
            button.Click += delegate { action(); };
            return button;
        }

        private static TextBlock Label(string text, double size, Brush brush, FontFamily face, bool bold)
        {
            return new TextBlock { Text = text, Foreground = brush, FontFamily = face, FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        }

        private static Brush Fixed(uint color)
        {
            var result = new SolidColorBrush(Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color));
            result.Freeze();
            return result;
        }

        private sealed class Row
        {
            internal readonly Border Root = new Border { BorderBrush = Line };
            private readonly TextBlock name = Label("", 13, Ink, Ya, true);
            private readonly TextBlock value = Label("", 17, Ink, Din, true);
            private readonly Spark graph;
            private readonly Grid metrics = new Grid();
            private BatteryReadout device;
            internal Row(History history)
            {
                graph=new Spark(history);
                var row = metrics;
                row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(103)});
                row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(77)});
                row.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(graph,1);
                var number = Fit(value, HorizontalAlignment.Right);
                Grid.SetColumn(number, 2);
                row.Children.Add(Fit(name, HorizontalAlignment.Left));
                row.Children.Add(graph);
                row.Children.Add(number);
                Root.Child = row;
            }
            private static Viewbox Fit(TextBlock text, HorizontalAlignment alignment)
            {
                return new Viewbox { Child = text, HorizontalAlignment = alignment, VerticalAlignment = VerticalAlignment.Center,
                    Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            }

            private void Attach(UIElement content, bool last)
            {
                if (Root.Child != content) Root.Child = content;
                Root.Visibility = Visibility.Visible;
                Root.BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1);
            }
            internal void Show(PeripheralBattery item, bool last, bool paused)
            {
                if (device == null) device = new BatteryReadout();
                Attach(device, last);
                Root.ToolTip = null;
                device.Refresh(item, paused);
            }
            internal void Show(KeyValuePair<string, string> item, bool last)
            {
                Attach(metrics, last);
                if (name.Text != item.Key) name.Text = item.Key;
                string next = string.IsNullOrWhiteSpace(item.Value) ? "—" : item.Value;
                if(value.Text!=next)value.Text=next;
                graph.Refresh(item.Key);
                Root.ToolTip=next=="NA"?"暂无可用温度，打开「设置 → 测温与显卡」查看原因。":null;
            }
        }

        // Shared by the actual MINI and both settings previews. Keep the meter
        // aligned with the performance sparklines and the percentage column.
        internal sealed class BatteryReadout : Grid
        {
            private readonly TextBlock category = Label("", 13, Ink, Ya, true);
            private readonly TextBlock model = Label("", 12, Ink, Din, false);
            private readonly TextBlock state = Label("", 11, Ink, Ya, true);
            private readonly TextBlock value = Label("", 17, Ink, Din, true);
            private readonly BatteryMeter meter = new BatteryMeter();
            private readonly DockPanel title = new DockPanel();
            private PeripheralBattery shown;
            private bool wasPaused;

            internal BatteryReadout()
            {
                Background = Brushes.Transparent;
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(103) });
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(77) });
                ColumnDefinitions.Add(new ColumnDefinition());
                DockPanel.SetDock(category, Dock.Left);
                title.Children.Add(category);
                model.Margin = new Thickness(7, 1, 2, 0);
                model.TextTrimming = TextTrimming.CharacterEllipsis;
                title.Children.Add(model);
                Children.Add(title);
                Grid.SetColumn(meter, 1);
                Children.Add(meter);
                var right = new DockPanel();
                DockPanel.SetDock(value, Dock.Right);
                right.Children.Add(value);
                state.TextAlignment = TextAlignment.Right;
                state.Margin = new Thickness(0, 0, 8, 0);
                right.Children.Add(state);
                Grid.SetColumn(right, 2);
                Children.Add(right);
            }

            internal void Refresh(PeripheralBattery item, bool paused)
            {
                if (shown == item && wasPaused == paused) return;
                shown = item;
                wasPaused = paused;
                Grid.SetColumnSpan(title, item.Wired ? 2 : 1);
                category.Text = item.Label;
                model.Text = item.ShortName == item.Label ? "" : item.ShortName;
                value.Text = paused ? "已暂停" : item.Readout;
                state.Text = paused ? "" : item.Wired ? "有线" : item.Charging == true ? "充电中" : "";
                meter.Visibility = paused || !item.Valid ? Visibility.Hidden : Visibility.Visible;
                if (!paused && item.Valid) meter.SetLevel(item.Percent);
                string detail = item.Name + "   " + value.Text + (paused ? "" : "   " + item.State);
                ToolTip = detail + "\n" + item.Source;
                AutomationProperties.SetName(this, detail);
            }
        }

        private sealed class BatteryMeter : FrameworkElement
        {
            private static readonly Brush Rest = Fixed(0xff525659), Low = Fixed(0xffff734b);
            private int level = -1;
            internal BatteryMeter()
            {
                Width = 70; Height = 20;
                VerticalAlignment = VerticalAlignment.Center;
                SnapsToDevicePixels = true;
            }
            internal void SetLevel(int percentage)
            {
                if (level == percentage) return;
                level = percentage;
                InvalidateVisual();
            }
            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawRoundedRectangle(Ink, null, new Rect(2, 3, 63, 14), 2, 2);
                dc.DrawRectangle(Ink, null, new Rect(66, 7, 2, 6));
                for (int i = 0; i < 10; i++)
                {
                    double x = 4 + 6 * i;
                    dc.DrawRectangle(Rest, null, new Rect(x, 6, 5, 8));
                    double fill = Math.Min(5, (level - i * 10) * .5);
                    if (fill > 0) dc.DrawRectangle(level <= 20 ? Low : Gold, null,
                        new Rect(x, 6, Math.Max(1, fill), 8));
                }
            }
        }

        private sealed class Spark:FrameworkElement
        {
            readonly History history;
            Metric metric;
            internal Spark(History log){history=log;Width=70;Height=21;VerticalAlignment=VerticalAlignment.Center;}
            public void Refresh(string name){
                if(metric==null||metric.Name!=name)metric=Array.Find(Metric.All,m=>m.Name==name);
                InvalidateVisual();
            }
            protected override void OnRender(DrawingContext dc){
                if(metric==null||history.Rows.Count==0)return;
                double low=double.PositiveInfinity,high=double.NegativeInfinity;
                int first=Math.Max(history.Rows.Count-32,0);
                for(int i=first;i<history.Rows.Count;i++){
                    var v=Metric.Value(history.Rows[i].Data,metric.Key);
                    if(v<low)low=v;if(v>high)high=v;
                }
                if(high<low)return;
                var line=new StreamGeometry();
                bool begun=false;var last=new Point();
                using(var path=line.Open()){
                    for(int i=first;i<history.Rows.Count;i++){
                        var v=Metric.Value(history.Rows[i].Data,metric.Key);
                        if(double.IsNaN(v))continue;
                        double x=Width-3-(history.Rows.Count-1-i)*((Width-6)/31d);
                        double y=high-low<.001?Height*.5:Height-4-(Height-8)*(v-low)/Math.Max(high-low,metric.Unit=="%"?5:.01);
                        last=new Point(x,y);
                        if(!begun){path.BeginFigure(last,false,false);begun=true;}else path.LineTo(last,true,false);
                    }
                }
                line.Freeze();
                dc.DrawLine(new Pen(Line,1),new Point(0,Height-2),new Point(Width,Height-2));
                dc.DrawGeometry(null,new Pen(Ink,1.25){LineJoin=PenLineJoin.Round},line);
                if(begun)dc.DrawEllipse(Gold,new Pen(Ink,.85),last,2.25,2.25);
            }
        }

        void Frame(System.Windows.Media.Imaging.BitmapSource pixels)
        {
            if(closed)return;
            bool change=hasFrame!=(pixels!=null);
            hasFrame=pixels!=null;
            if(liveTexture.ImageSource!=pixels)liveTexture.ImageSource=pixels;
            lens.Live(pixels);
            if(!change)return;
            scene.Visibility=hasFrame?Visibility.Visible:Visibility.Collapsed;
            contours.Opacity=lens.SurveyActive?0:settings.MapDensity/100d;
            // The duplicated scene is blurred in the lens, so disable the auxiliary blur HWND.
            Paint();
        }
        void RefreshLive()
        {
            contours.Opacity=lens.SurveyActive?0:settings.MapDensity/100d;
            bool run=!closed&&IsVisible&&IsLoaded&&settings.LiveGlass&&settings.Liquid&&settings.LiquidWidget&&
                settings.Refraction>0&&transparency>0&&!SystemParameters.HighContrast&&RenderCapability.IsPixelShaderVersionSupported(3,0);
            if(run){
                double w=ActualWidth,h=ActualHeight;
                if(w<2||h<2)return;
                double margin=Math.Ceiling(frost*.29);
                soft.Radius=margin;
                scene.Margin=new Thickness(-margin);
                liveTexture.Viewport=new Rect(margin/(w+2*margin),margin/(h+2*margin),w/(w+2*margin),h/(h+2*margin));
                if(feed==null)feed=new SceneFeed(new WindowInteropHelper(this).Handle,Frame);
            }else if(feed!=null){
                feed.Dispose();feed=null;Frame(null);
            }
        }
        internal void SetBase(Color color){paper.Color=color; if(extras!=null)extras.SetBase(color);}
        public void SetMaterial(int amount,int blur,int map,bool art)
        {
            bool update=transparency!=amount||frost!=blur;
            contours.SyncDensity();
            lens.Set(settings.Liquid&&settings.LiquidWidget,settings.Refraction,settings.Edge,settings.Dispersion,
                settings.Highlight,blur,amount,14,settings.CenterPower,settings.Relief,map);
            transparency=amount;frost=blur;contours.Opacity=lens.SurveyActive?0:map/100d;
            hero.Visibility=art?Visibility.Visible:Visibility.Collapsed;
            controls.Visibility=art?Visibility.Collapsed:Visibility.Visible;
            if(Math.Abs(Height-TableHeight)>.1 || Compact!=(band.Visibility==Visibility.Visible))LayoutRows();
            else if(Compact)RenderPage();
            if(update&&new WindowInteropHelper(this).Handle!=IntPtr.Zero)Paint();
            RefreshLive();
            SyncExtras();
        }

        private void Paint()
        {
            if(PlatformSupport.IsWindows10){
                native=WidgetBlur.Apply(this,hasFrame?0:frost);
                bool readable=native&&!SystemParameters.HighContrast;
                paper.Opacity=readable?1-transparency/100d:1;
                MaterialStatus=!readable?"兼容模式 · 实色":hasFrame?"实时画面折射":
                    frost==0?"已关闭":"Windows 10 · 兼容玻璃";
                ribbon.Opacity=.79;
                return;
            }
            if(hasFrame){
                WidgetBlur.Apply(this,0);
                if(!native)Glass.Apply(this,0,0);
                paper.Opacity=1-transparency/100d;
                MaterialStatus="实时画面折射";
                return;
            }
            if(!native) Glass.Apply(this,0,0);
            native=WidgetBlur.Apply(this,frost);
            if(native){
                paper.Opacity=1-transparency/100d;
                MaterialStatus="桌面合成";
            }else{
                string label=Glass.Apply(this,frost>0?1:0,(int)((100-transparency)*.8));
                paper.Opacity=label.StartsWith("不可用")?1:.07+(100-transparency)*.002;
                MaterialStatus="兼容模式 · "+label;
            }
            ribbon.Opacity=.79;
        }
        public void Update(List<KeyValuePair<string,string>> items, List<PeripheralBattery> batteries = null, bool paused = false)
        {
            if (closed) return;
            this.paused = paused;
            int length = items == null ? 0 : items.Count;
            bool changed = length != data.Count || Compact != (band.Visibility == Visibility.Visible);
            for (int i = 0; !changed && i < length; i++) changed = items[i].Key != data[i].Key;
            data.Clear();
            if (items != null) data.AddRange(items);
            int previous = devices.Count;
            devices.Clear();
            if (batteries != null) devices.AddRange(batteries);
            if (changed) page = 0;
            if (changed || previous != devices.Count) LayoutRows();
            else RenderPage();
        }

        private void LayoutRows()
        {
            bandHost.Visibility = band.Visibility = Compact ? Visibility.Visible : Visibility.Collapsed;
            contours.Visibility = Compact ? Visibility.Collapsed : Visibility.Visible;
            if (Compact)
            {
                pager.Visibility = table.Visibility = empty.Visibility = Visibility.Collapsed;
                page = 0;
                pages = 1;
                timer.Stop();
                RenderPage();
                FitLater();
                return;
            }
            // Leave up to three devices visible at the bottom of every page.
            // On very short displays, or with many devices, paginate all rows.
            int available = Math.Min(capacity, MaxRows + Math.Min(BatterySlots, devices.Count));
            fixedRows = data.Count > 0 && devices.Count <= BatterySlots && devices.Count < available ? devices.Count : 0;
            int scrolling = TotalRows - fixedRows, perPage = available - fixedRows;
            pages = Math.Max(1, (scrolling + perPage - 1) / perPage);
            // Balance the pages to avoid a mostly empty final page.
            count = (scrolling + pages - 1) / pages + fixedRows;
            page = Math.Min(page, pages - 1);
            pager.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            table.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Height = TableHeight;
            RunTimer();
            RenderPage();
            FitLater();
        }

        private void RunTimer()
        {
            timer.Stop();
            if (IsVisible && !closed && pages > 1) timer.Start();
        }

        private void Step(int delta)
        {
            page = (page + delta + pages) % pages;
            RenderPage();
            RunTimer();
        }

        private void RenderPage()
        {
            if (Compact)
            {
                var readings = new List<KeyValuePair<string,string>>(data);
                Main.AppendPeripheralReadings(readings,devices,paused);
                band.Refresh(readings,settings);
                // A wider live reading may require a new line even when the
                // number of metrics and devices stays the same.
                if (Height != TableHeight)
                {
                    Height = TableHeight;
                    FitLater();
                }
                return;
            }
            int scrolling = TotalRows - fixedRows;
            int first = page * scrolling / pages, end = (page + 1) * scrolling / pages;
            string text = (page + 1).ToString("00") + "   /   " + pages.ToString("00");
            if (counter.Text != text) counter.Text = text;
            int slot = 0;
            for (int i = first; i < end; i++)
            {
                bool last = fixedRows == 0 && i == end - 1;
                if (i < data.Count) rows[slot++].Show(data[i], last);
                else rows[slot++].Show(devices[i - data.Count], last, paused);
            }
            for (int i = 0; i < fixedRows; i++) rows[slot++].Show(devices[i], i == fixedRows - 1, paused);
            while (slot < rows.Length) rows[slot++].Root.Visibility = Visibility.Collapsed;
        }

        private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x0112 && (wp.ToInt64() & 0xfff0) == 0xf060) // SC_CLOSE (Alt+F4)
            {
                handled = true;
                Dispatcher.BeginInvoke(new Action(delegate { if (!closed) hideMini(); }));
            }
            else if (msg == 0x007e || msg == 0x02e0 || msg == 0x001a) FitLater();
            return IntPtr.Zero;
        }

        private void FitLater()
        {
            if (queued || moving || closed || !IsVisible) return;
            queued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                queued = false;
                if (moving || closed || !IsVisible) return;
                var source = PresentationSource.FromVisual(this) as HwndSource;
                if (source == null || source.CompositionTarget == null) return;
                var area = Screen.FromHandle(source.Handle).WorkingArea;
                double scale = source.CompositionTarget.TransformToDevice.M11;
                // Grow to fit all rows. Only scroll continuously when the
                // entire work area on this monitor is shorter than the card.
                workHeight = (int)Math.Floor(area.Height / scale);
                if (Compact && Height != TableHeight) { Height = TableHeight; FitLater(); return; }
                int limit = Math.Max(1, Math.Min(rows.Length, (int)((area.Height / scale - HeaderSize - 36) / RowSize)));
                if (limit != capacity) { capacity = limit; LayoutRows(); return; }
                Bounds r;
                if (!GetWindowRect(source.Handle, out r)) return;
                int x = Math.Max(area.Left, Math.Min(area.Right - r.Right + r.Left, r.Left));
                int y = Math.Max(area.Top, Math.Min(area.Bottom - r.Bottom + r.Top, r.Top));
                if (x != r.Left || y != r.Top) SetWindowPos(source.Handle, IntPtr.Zero, x, y, 0, 0, 0x0015);
                PlaceExtras();
            }));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
    }
}
