using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

[assembly:AssemblyTitle("RELAY 界标 · 系统性能监视器")]
[assembly:AssemblyProduct("RELAY Monitor")]
[assembly:AssemblyVersion(Relay.PlatformSupport.AssemblyVersion)]
[assembly:AssemblyFileVersion(Relay.PlatformSupport.AssemblyVersion)]

namespace Relay
{
    internal static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            if(args.Length==1&&args[0]==GlassWorker.Switch){Environment.ExitCode=GlassWorker.Serve();return;}
            bool first;
            using(var evt=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Relay_PerfMonitor_496b74a2",out first))
            using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Relay_PerfMonitor_496b74a2_Quit"))
            using(var menu=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Relay_PerfMonitor_496b74a2_Terminal"))
            using(var recover=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Relay_PerfMonitor_496b74a2_Restore")){
                if(args.Contains("--exit")){if(!first)quit.Set();return;}
                bool restore=args.Contains("--restore-display");
                if(!first){
                    if(restore)recover.Set();
                    else if(args.Contains("--terminal"))menu.Set();
                    else if(!args.Contains("--tray"))evt.Set();
                    return;
                }
                try{
                    var app=CreateApp();
                    bool firstRun=!File.Exists(Prefs.FilePath);
                    var win=new Main();
                    var callback=ThreadPool.RegisterWaitForSingleObject(evt,delegate{
                        app.Dispatcher.BeginInvoke(new Action(win.Reveal));
                    },null,-1,false);
                    var onMenu=ThreadPool.RegisterWaitForSingleObject(menu,delegate{
                        app.Dispatcher.BeginInvoke(new Action(win.ShowTerminal));
                    },null,-1,false);
                    var onQuit=ThreadPool.RegisterWaitForSingleObject(quit,delegate{
                        app.Dispatcher.BeginInvoke(new Action(win.Exit));
                    },null,-1,true);
                    var onRestore=ThreadPool.RegisterWaitForSingleObject(recover,delegate{
                        app.Dispatcher.BeginInvoke(new Action(win.RestoreDisplay));
                    },null,-1,false);
                    app.MainWindow=win;
                    app.Startup+=delegate{
                        if(restore)win.p.LiveGlass=false;
                        else if(args.Contains("--live-glass")){win.p.LiveGlass=true;win.Changed();}
                        if(args.Contains("--native-launcher")){win.p.NativeLauncher=true;win.Changed();}
                        win.BeginDesktop();
                        if(restore){win.RestoreDisplay();return;}
                        if(firstRun||args.Contains("--setup")||args.Contains("--sensors")){win.Reveal();win.Navigate(8);}
                        else if(args.Contains("--settings")){win.Reveal();win.Navigate(5);}
                        if(args.Contains("--peripherals")){win.Reveal();win.OpenPeripherals(5);}
                        if(args.Contains("--island")){win.Reveal();win.Navigate(10);}
                        if(args.Contains("--avatars")){win.Reveal();win.OpenAvatars();}
                        if(args.Contains("--terminal")||(!firstRun&&args.Length==0&&win.p.NativeLauncher&&win.p.LauncherOn))
                            win.ShowTerminal();
                        if(args.Contains("--weather")){
                            win.Reveal();win.OpenWeatherSettings(5);
                            if(win.p.WeatherMode==1||win.p.WeatherMode==2)
                                win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>win.UpdateWeather(true)));
                        }
                        if(args.Contains("--liquid")){win.Reveal();win.OpenOptics(5);}
                    };
                    app.Run();
                    callback.Unregister(null);
                    onMenu.Unregister(null);
                    onQuit.Unregister(null);
                    onRestore.Unregister(null);
                }catch(Exception e){
                    try{Directory.CreateDirectory(Prefs.Folder);File.WriteAllText(Path.Combine(Prefs.Folder,"error.txt"),e.ToString());}catch{}
                    MessageBox.Show("窗口启动或运行遇到问题。\n"+e.Message,"RELAY");
                }
            }
        }
        internal static Application CreateApp(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Styles.xaml"))
                app.Resources=(ResourceDictionary)XamlReader.Load(s);
            return app;
        }
    }

    internal partial class Main:Window
    {
        internal bool StartHidden=false,started;
        internal Prefs p;
        internal int page;
        internal bool test;
        readonly History history=new History();
        internal Sample current=new Sample();
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
        readonly DispatcherTimer saveTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(380)};
        readonly Telemetry telemetry=new Telemetry();
        readonly Gpu gpu=new Gpu();
        readonly Sensors sensors=new Sensors();
        readonly DiskActivity diskActivity=new DiskActivity();
        Timer diskTimer;
        int diskRunning,diskEpoch;
        string busyDrive;
        double diskPercent=double.NaN;
        readonly List<Action> refresh=new List<Action>();
        Taskbar bar;
        Mini mini;
        Forms.NotifyIcon tray;
        System.Drawing.Icon trayIcon;
        bool busy,paused,closing,failed;
        DateTime alertTime,noticeUntil,lowRate;
        readonly int[] over=new int[3];
        readonly string[] alarmNames={"cpu","ram","gpuTemp"};
        string notice="",glassLabel;
        int group=0;
        string detail="cpu";
        readonly LiquidLens panelLens=new LiquidLens();
        SceneFeed panelFeed;
        readonly Contours contours=new Contours();
        readonly Grid root=GridOf("*","56 * 32");
        readonly ScrollViewer body=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};
        readonly StackPanel nav=Stack(true);
        readonly TextBlock status=T("",12,Muted), foot=T("",12,Muted),clock=T("",15,White,false,Mono);
        readonly TextBlock pin=I("\uE718",15,White),max=I("\uE922",12,White);
        readonly SolidColorBrush Ice=new SolidColorBrush(Colors.White), Smoke=new SolidColorBrush(Color.FromRgb(23,26,28)),Fog=new SolidColorBrush(Color.FromRgb(226,230,230)), Ribbon=new SolidColorBrush(Color.FromRgb(19,21,22));
        internal Main(bool testing=false)
        {
            test=testing;
            p=test?new Prefs():Prefs.Load();
            Contours.SetDensity(p.ContourDensity);
            logoInk.Color=LogoColor.From(p);
            ApplyPalette();
            latestArtwork=Artwork.Load(test);
            artwork=Artwork.Select(p.PinnedArtwork,latestArtwork);
            if(artwork==null){
                artwork=latestArtwork;p.PinnedArtwork="";
                galleryMessage="原先选定的插画不可用，已恢复跟随最新";
            }
            ShowInTaskbar=false;Title="RELAY   /   界标性能监视器";WindowStyle=WindowStyle.None;
            Background=Ghost;FontFamily=Ya;FontSize=14;UseLayoutRounding=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            WindowChrome.SetWindowChrome(this,new WindowChrome{GlassFrameThickness=new Thickness(-1),CaptionHeight=0,ResizeBorderThickness=new Thickness(6),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Rect work=SystemParameters.WorkArea;
            MinWidth=Math.Min(895,work.Width);MinHeight=Math.Min(540,work.Height);
            Width=Math.Min(Math.Max(MinWidth,p.Width),work.Width);Height=Math.Min(Math.Max(MinHeight,p.Height),work.Height);
            Topmost=p.Top;
            root.Background=Fog; Content=root;
            Add(root,contours);Grid.SetRowSpan(contours,3);contours.Opacity=p.PanelContours/100d;
            Add(root,TitleRow());PaintAppIcon();Add(root,body,0,1);Add(root,StatusRow(),0,2);
            Add(root,panelLens);Grid.SetRowSpan(panelLens,3);
            Panel.SetZIndex(panelLens,-1);
            IsVisibleChanged+=delegate{ApplyPanelLens();if((page==10||page==11)&&islandCycle!=null)ConfigureIsland();};
            SourceInitialized+=delegate{Material();};
            StateChanged+=delegate{
                ApplyPanelLens();
                max.Text=WindowState==WindowState.Maximized?"\uE923":"\uE922";
                root.Margin=WindowState==WindowState.Maximized?new Thickness(7):new Thickness(0);
            };
            Loaded+=delegate{
                Material();Navigate(page);
                if(!test&&!started){BeginDesktop();if(StartHidden)Hide();}
            };
            saveTimer.Tick+=delegate{Save();};
            Closing+=(s,e)=>{
                if(!test && p.TrayClose&&!closing){e.Cancel=true;Hide();Save();}
            };
            Closed+=delegate{Cleanup();};
            Application.Current.SessionEnding+=delegate{closing=true;};
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){
                    if(e.OriginalSource is TextBox){
                        if(page==5 && settingsQuery!=null){settingsQuery.Clear();Keyboard.ClearFocus();e.Handled=true;}
                        return;
                    }
                    ReturnPage();e.Handled=true;return;
                }
                if(Keyboard.Modifiers!=ModifierKeys.Control)return;
                if(e.Key>=Key.D1 && e.Key<=Key.D8){int k=e.Key-Key.D1;Navigate(Sections[k==6?7:k==7?6:k]);e.Handled=true;}
                else if(e.Key==Key.F&&page==5&&settingsQuery!=null){settingsQuery.Focus();settingsQuery.SelectAll();e.Handled=true;}
                else if(e.Key==Key.OemComma){Navigate(5);e.Handled=true;}
                else if(e.Key==Key.E){ExportData();e.Handled=true;}
                else if(e.Key==Key.Space){TogglePause();e.Handled=true;}
            };
        }
        internal void BeginDesktop(){
            if(started||test)return;
            started=true;powerAction=LocalPower.Request;accountAction=LocalAccount.Request;SceneFeed.Rate=p.LiveRate;SetupTray();sensors.Client.Enable(p.SensorLink);
            bar=new Taskbar(Reveal);ConfigureBar();if(p.LauncherOn){WarmAtlas();LoadCatalog();LoadAccount();}
            BeginWeather();
            if(p.MiniOn)ShowMini(true);
            StartAvatarShuffle();ConfigureIsland();StartPeripherals();
            StartArtworkChecks();StartAvatarChecks();
            diskTimer=new Timer(ReadActivity,null,0,1000);
            timer.Interval=TimeSpan.FromMilliseconds(480);timer.Tick+=delegate{Read();};timer.Start();Read();
        }
        void WidgetMaterial(){
            ApplyPanelLens();
            if(mini!=null){mini.SetBase(MiniPaper());mini.SetMaterial(p.WidgetTransparency,p.WidgetBlur,p.MapDensity,p.WidgetArt);}
        }
        void Material(){
            glassLabel=Glass.Apply(this,p.Material,p.Tint);
            bool opaque=p.Material==0 || glassLabel.StartsWith("不可用");
            double mix=p.Tint/100d;
            Fog.Opacity=opaque?1:p.PanelBase!="E2E6E6"?.44+mix*.56:p.Material==2?.055+mix*.40:.075+mix*.25;
            Ice.Opacity=opaque?1:.28+mix*.52;
            Smoke.Opacity=opaque?1:.73+mix*.22;
            Ribbon.Opacity=opaque?1:.77+mix*.19;
            WidgetMaterial();
        }
        void ApplyPanelLens(){
            bool enabled=p.Liquid&&p.LiquidPanel&&p.Material!=0;
            panelLens.Set(enabled,p.Refraction,p.Edge,p.Dispersion,p.Highlight,p.Material==2?55:34,100-p.Tint,
                WindowState==WindowState.Maximized?0:8,p.CenterPower,p.Relief,p.PanelContours);
            contours.SyncDensity();
            contours.Opacity=panelLens.SurveyActive?0:p.PanelContours/100d;
            // Keep the settings pages available even when a viewer uses desktop duplication.
            bool play=page<5&&enabled&&p.LiveGlass&&!closing&&IsVisible&&IsLoaded&&WindowState!=WindowState.Minimized&&
                p.Refraction>0&&p.Tint<100&&panelLens.Supported;
            if(play&&panelFeed==null)panelFeed=new SceneFeed(new WindowInteropHelper(this).Handle,panelLens.Live);
            else if(!play&&panelFeed!=null){
                panelFeed.Dispose();panelFeed=null;panelLens.Live(null);
            }
        }
        internal void Reveal(){
            if(closing)return;
            Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();RefreshUI();Read();
        }
        internal void RestoreDisplay(){
            if(closing)return;
            p.LiveGlass=false;
            p.BarOn=true;
            ShowMini(true);
            ApplyOptics();
            Reveal();
            if(WindowState==WindowState.Normal){
                Rect area=SystemParameters.WorkArea;
                Left=area.Left+Math.Max(0,(area.Width-ActualWidth)/2);
                Top=area.Top+Math.Max(0,(area.Height-ActualHeight)/2);
            }
            OpenOptics(5);
            Notify("已关闭实时画面折射，恢复主界面、MINI 和任务栏");
            Save();
        }
        void SetupTray(){
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Relay.ico"))trayIcon=new System.Drawing.Icon(s,32,32);
            tray=new Forms.NotifyIcon{Icon=trayIcon,Text="RELAY  ·  界标监控",Visible=true};
            SyncTrayLogo();SaveShortcutIcon();
            tray.MouseClick+=(sender,e)=>{if(e.Button==Forms.MouseButtons.Left)Reveal();};
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("打开总览",null,delegate{Reveal();Navigate(0);});
            menu.Items.Add("个人终端 · 开始菜单",null,delegate{OpenTerminal();});
            menu.Items.Add("开始菜单设置",null,delegate{Reveal();Navigate(16);});
            menu.Items.Add("设置中心",null,delegate{Reveal();Navigate(5);});
            menu.Items.Add("恢复界面显示",null,delegate{RestoreDisplay();});
            var pause=menu.Items.Add("暂停采样",null,delegate{TogglePause();});
            menu.Items.Add(new Forms.ToolStripSeparator());
            var miniToggle=menu.Items.Add("桌面工具",null,delegate{ShowMini(!p.MiniOn);});
            menu.Items.Add("桌面工具设置",null,delegate{Reveal();Navigate(12);});
            menu.Items.Add("外设电量",null,delegate{Reveal();OpenPeripherals(5);});
            menu.Items.Add("天气设置",null,delegate{Reveal();OpenWeatherSettings(5);});
            menu.Items.Add("重置桌面工具位置",null,delegate{
                ShowMini(true);
                mini.ResetPosition();
                p.WeatherX=p.WeatherY=p.NoteX=p.NoteY=null;
                mini.SyncExtras();
                Changed();
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            var show=menu.Items.Add("任务栏数据条",null,delegate{SetStrip(!p.BarOn);});
            menu.Items.Add("任务栏设置",null,delegate{Reveal();Navigate(4);});
            menu.Items.Add(new Forms.ToolStripSeparator());
            var islandToggle=menu.Items.Add("灵动岛",null,delegate{SetIslandVisible(!p.IslandOn);});
            menu.Items.Add("灵动岛设置",null,delegate{Reveal();Navigate(10);});
            menu.Items.Add("更换灵动岛头像…",null,delegate{Reveal();OpenAvatars();});
            menu.Opening+=delegate{islandToggle.Text=p.IslandOn?"隐藏灵动岛":"显示灵动岛";};
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("插画图库",null,delegate{Reveal();OpenGallery();});
            menu.Items.Add("导入本地图片…",null,delegate{Reveal();OpenGallery();Dispatcher.BeginInvoke(new Action(PickLocalPictures));});
            var checkArt=menu.Items.Add("立即更新插画",null,delegate{CheckArtwork(true,true);});
            menu.Opening+=delegate{checkArt.Enabled=!checkingArt;checkArt.Text=checkingArt?"正在检查插画…":"立即更新插画";};
            menu.Items.Add("测温与显卡",null,delegate{Reveal();Navigate(8);});
            menu.Items.Add("液态玻璃",null,delegate{Reveal();OpenOptics(5);});
            var live=menu.Items.Add("关闭实时画面折射",null,delegate{
                if(!p.LiveGlass||!p.Liquid){Reveal();OpenOptics(5);return;}
                p.LiveGlass=false;ApplyOptics();if(IsVisible&&page==9)Navigate(9,true);
            });
            menu.Opening+=delegate{live.Text=p.LiveGlass&&p.Liquid?"关闭实时画面折射":"设置实时画面折射…";};
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出 RELAY",null,delegate{Exit();});
            menu.Opening+=delegate{pause.Text=paused?"继续采样":"暂停采样";show.Text=p.BarOn?"隐藏任务栏数据条":"显示任务栏数据条";miniToggle.Text=p.MiniOn?"隐藏桌面工具":"显示桌面工具";};
            tray.ContextMenuStrip=menu;
        }
        internal void Exit(){closing=true;Close();}
        void ShowMini(bool on){
            if(closing)return;
            if(on){
                if(mini==null)mini=new Mini(delegate{Reveal();Navigate(0);},()=>ShowMini(false),()=>{Reveal();OpenMetrics(12,12);},
                    ()=>{Reveal();Navigate(12);},p,history,artwork,Changed,logoInk);
                mini.OpenWeather=delegate{Reveal();OpenWeatherSettings(12);};
                WidgetMaterial();
                UpdateMini();
                mini.Show();
            }else if(mini!=null)mini.Hide();
            p.MiniOn=on;Changed();
            if(page==12||page==5||page==3&&metricOwner==12)Navigate(page,true);
        }
        void ResetTile(Mini.TileKind kind){
            if(kind==Mini.TileKind.Weather)p.WeatherX=p.WeatherY=null;
            else if(kind==Mini.TileKind.Notes)p.NoteX=p.NoteY=null;
            if(mini!=null)mini.SyncExtras();
            Changed();
        }
        void UpdateMini(){
            if(mini==null)return;
            var items=p.MiniCompact?ShortReadings(p.MiniItems):
                p.MiniItems.Select(k=>new KeyValuePair<string,string>(Metric.Index[k].Name,paused?"已暂停":Val(k))).ToList();
            mini.Update(items,MiniBatteries(),paused);
        }
        void Cleanup(){
            closing=true;peripheralTimer.Stop();weatherTimer.Stop();StopTerminal();timer.Stop();artTimer.Stop();StopAvatars();StopIsland();Save();
            if(diskTimer!=null)diskTimer.Dispose();
            diskActivity.Dispose();
            if(panelFeed!=null){panelFeed.Dispose();panelFeed=null;}
            if(bar!=null)bar.Dispose();
            if(mini!=null)mini.Hide();
            if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();trayIcon.Dispose();if(tintedTrayIcon!=null)tintedTrayIcon.Dispose();if(appShellIcon!=null)appShellIcon.Dispose();}
            sensors.Dispose();if(!busy){telemetry.Dispose();gpu.Dispose();}
            if(!test){SceneFeed.Shutdown();Application.Current.Shutdown();}
        }
        void Save(){
            saveTimer.Stop();
            if(test)return;
            SyncTrayLogo();SaveShortcutIcon();
            if(WindowState==WindowState.Normal){p.Width=Width;p.Height=Height;}
            if(!p.Save())Notify("配置保存失败，请检查本地目录权限");
        }
        internal void Changed(){saveTimer.Stop();if(!test)saveTimer.Start();}
        // Keep the Windows 11 radius when the same profile is used on both systems.
        int BarBlur { get { return PlatformSupport.IsWindows10 ? ((p.Win10TaskbarBlur ?? (p.GlassBlur>0)) ? 32 : 0) : p.GlassBlur; } }
        void ConfigureBar(){
            if(bar!=null){
                SyncNativeLauncher();
                bar.SetLauncher(p.LauncherOn&&nativeTerminal==null,ToggleLauncher,p.LauncherPosition,p.LauncherInset,LauncherMoved);
                bar.SetLiquid(p.Liquid&&p.LiquidBar,p.Refraction,p.Edge,p.Dispersion,p.Highlight,p.LiveGlass,p.CenterPower,p.Relief*p.TaskbarContours/100);bar.Configure(p.BarOn,p.Position,p.Offset,p.DoubleRow,p.Opacity,p.Style,p.HideFull,p.GlassTransparency,BarBlur,p.GlassTone,p.TaskbarContours);UpdateBar();}
        }
        List<KeyValuePair<string,string>> ShortReadings(List<string> keys){
            return keys.Select(k=>new KeyValuePair<string,string>(Metric.Index[k].Short,paused?"Ⅱ":Val(k,true))).ToList();
        }
        List<KeyValuePair<string,string>> CompactReadings(List<PeripheralBattery> devices){
            var data=ShortReadings(p.MiniItems);
            AppendPeripheralReadings(data,devices,paused);
            return data;
        }
        List<KeyValuePair<string,string>> BarReadings(){
            var data=ShortReadings(p.Bar);
            AppendPeripheralReadings(data,BarBatteries(),paused);
            return data;
        }
        void UpdateBar(){if(bar!=null)bar.Update(BarReadings());}
        void MergeActivity(){
            if(string.IsNullOrEmpty(busyDrive)){
                current.Values.Remove("busyDisk");current.Info.Remove("busyDrive");
            }else{
                current.Values["busyDisk"]=diskPercent;
                current.Info["busyDrive"]=busyDrive;
            }
        }
        // PDH needs the same one-second sample window for every local drive.
        // This timer does not depend on the chart interval or the GPU provider.
        void ReadActivity(object state){
            if(Interlocked.Exchange(ref diskRunning,1)!=0)return;
            int epoch=Volatile.Read(ref diskEpoch);
            try{
                string drive=null;double percent=double.NaN;
                try{if(!diskActivity.TryRead(out drive,out percent))drive=null;}
                catch(Exception){drive=null;}
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(closing||paused||epoch!=diskEpoch)return;
                    busyDrive=drive;diskPercent=percent;MergeActivity();
                    if(islandKey=="disk")DrawIsland();
                    if(p.BarOn&&p.Bar.Contains("busyDisk"))UpdateBar();
                    if(p.MiniOn&&p.MiniItems.Contains("busyDisk"))UpdateMini();
                    if(IsVisible&&WindowState!=WindowState.Minimized&&(page==4||page==3||page==1||page==0||page==12||page==5))RefreshUI();
                }));
            }finally{Interlocked.Exchange(ref diskRunning,0);}
        }
        void Read(){
            clock.Text=DateTime.Now.ToString("HH:mm:ss");
            if(paused && IsVisible)RefreshUI();
            if(busy||closing||paused||test)return;
            bool view=IsVisible&&WindowState!=WindowState.Minimized;
            bool procs=view&&(page==2 || (page==0&&p.Rank));
            busy=true;
            ThreadPool.QueueUserWorkItem(delegate{
                Sample s=null;
                try{s=telemetry.Read(procs);gpu.Read(s.Values,s.Info);sensors.Read(s.Values,s.Info);}catch{}
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    busy=false;
                    if(closing||paused)return;
                    failed=s==null;
                    if(failed)Array.Clear(over,0,over.Length);
                    else{
                        current=s;MergeActivity();history.Put(s);
                        timer.Interval=TimeSpan.FromMilliseconds(history.Rows.Count<2?480:p.Interval);
                        UpdateBar();CheckAlerts();
                        if(p.MiniOn)UpdateMini();
                        if(DateTime.Now>=lowRate && tray!=null){
                            tray.Text="RELAY   CPU "+Val("cpu",true)+"   GPU "+Val("gpu",true)+"   RAM "+Val("ram",true);lowRate=DateTime.Now.AddSeconds(3);
                        }
                    }
                    DrawIsland();
                    if(IsVisible&&WindowState!=WindowState.Minimized)RefreshUI();
                }));
            });
        }
        void CheckAlerts(){
            if(!p.Alarm){Array.Clear(over,0,over.Length);return;}
            int[] limits={p.CpuLimit,p.RamLimit,p.HeatLimit};
            var hits=new List<string>();
            for(int j=0;j<limits.Length;j++){
                string key=alarmNames[j];
                over[j]=Num(key)>=limits[j]?over[j]+1:0;
                if(over[j]>=3)hits.Add(Metric.Index[key].Name+" 达到 "+Val(key));
            }
            if(hits.Count==0 || (DateTime.Now-alertTime).TotalMinutes<3)return;
            alertTime=DateTime.Now;
            string msg=string.Join("，",hits);
            Notify(msg);
            if(tray!=null)tray.ShowBalloonTip(4500,"RELAY  /  资源提醒",msg,Forms.ToolTipIcon.Warning);
        }
        internal void RefreshUI(){
            clock.Text=DateTime.Now.ToString("HH:mm:ss");
            status.Text=DateTime.Now<noticeUntil?notice:failed?"采样暂不可用，正在重试":paused?"采样已暂停":history.Rows.Count<2?"正在连接传感器":"实时监测   ·   "+(p.Interval/1000d).ToString("0.#")+" s";
            foot.Text=Info("os")+"      /      "+Info("cpu").Replace("Processor","").Trim()+"      /      "+Info("gpuKind")+"  "+Info("gpu");
            foreach(var action in refresh.ToArray())action();
        }
        void Notify(string msg){notice=msg;noticeUntil=DateTime.Now.AddSeconds(5);status.Text=msg;}
        void Watch(Action a){refresh.Add(a);}
        string Val(string key,bool compact=false){return Metric.Index[key].Text(current,compact);}
        double Num(string key){return Metric.Value(current.Values,key);}
        string Info(string key){string x;return current.Info.TryGetValue(key,out x)&&!string.IsNullOrWhiteSpace(x)?x:"—";}
        void TogglePause(){
            paused=!paused;Array.Clear(over,0,over.Length);
            Interlocked.Increment(ref diskEpoch);
            if(!paused)diskActivity.ResetInterval();
            if(diskTimer!=null)diskTimer.Change(paused?Timeout.Infinite:0,1000);
            busyDrive=null;MergeActivity();
            UpdateBar();if(p.MiniOn)UpdateMini();
            if(islandCycle!=null)ConfigureIsland(true);
            if(!paused){Read();ScanPeripherals();}Navigate(page,true);
        }
        void ExportData(){
            if(history.Rows.Count==0){Notify("尚未收到数据");return;}
            var d=new SaveFileDialog{Filter="CSV 表格 (*.csv)|*.csv",FileName="Relay-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"};
            if(d.ShowDialog(this)==true)try{history.Export(d.FileName);Notify("已导出 "+history.Rows.Count+" 次采样");}catch(Exception e){MessageBox.Show(this,e.Message,"导出失败");}
        }
        void Maximize(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
        FrameworkElement TitleRow(){
            var row=GridOf("a a * a");row.Background=Ribbon;
            var mark=GridOf("*");defaultMark=EndfieldLogo(38,logoInk);Add(mark,defaultMark);Add(mark,customMark);
            var brand=Row(mark,Pad(T("RELAY",21,White,true,Din),10,2));
            Add(row,Pad(brand,20,0,17));
            Add(row,nav,1);
            var right=Stack(true);
            Add(right,Pad(clock,4,0,14));Add(right,Pad(Box(B("#47FFFFFF"),null,16,1),0,0,7));
            Action<TextBlock,string,Action> add=(ico,hint,click)=>{var btn=Btn(ico,click,Ghost,White,40,0);btn.Width=37;btn.ToolTip=hint;Add(right,btn);};
            pin.Foreground=p.Top?Yellow:White;
            add(pin,"窗口置顶",delegate{Topmost=p.Top=!p.Top;pin.Foreground=p.Top?Yellow:White;Changed();});
            add(I("\uE921",12,White),"收起详细面板",Hide);
            add(max,"最大化 / 还原",Maximize);
            add(I("\uE8BB",13,White),"关闭窗口",Close);
            Add(row,Pad(right,0,0,5),3);
            row.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount>1)Maximize();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();};
            row.SizeChanged+=delegate{clock.Visibility=row.ActualWidth<1080?Visibility.Collapsed:Visibility.Visible;CompactNavigation();};
            return row;
        }
        void CompactNavigation(){
            bool tight=ActualWidth<1000;
            foreach(Button b in nav.Children.OfType<Button>()){
                b.Padding=new Thickness(tight?6:9,0,tight?6:9,0);
                ((StackPanel)b.Content).Children[0].Visibility=tight?Visibility.Collapsed:Visibility.Visible;
            }
        }
        FrameworkElement StatusRow(){
            var g=GridOf("a * a");g.Background=B("#52FFFFFF");
            Add(g,Pad(Row(Box(B("#29A171"),null,7,7),Pad(status,8)),24,0,25));
            Add(g,foot,1);foot.HorizontalAlignment=H.Center;
            Add(g,Pad(Row(T("RLY  /  "+PlatformSupport.Release,11,Muted,true,Mono),Pad(Stripes(35,8,Muted),10)),20,0,24),2);
            return g;
        }
        static readonly string[] Pages={"总览","资源详情","进程","桌面工具","任务栏","灵动岛","开始菜单","设置"};
        static readonly int[] Sections={0,1,2,12,4,10,16,5};
        static readonly string[] Icons={"\uE80F","\uE9D9","\uE8FD","\uEE49","\uE7F4","\uE91C","\uECAA","\uE713"};
        internal void Navigate(int target,bool keep=false){
            if(target==7&&editingArt==null)target=6;
            if(target!=7)editingArt=null;
            if(target!=6 || thumbnails.Count>8)thumbnails.Clear();
            double offset=keep?body.VerticalOffset:0;
            if(page==10||page==11)LeaveIslandPage();
            if(page==18){lyricPreview=null;lyricChanged=null;}
            if(page==11)LeaveAvatarPage();
            settingsQuery=null;refreshBrand=null;portraitChanged=null;page=target;ApplyPanelLens();nav.Children.Clear();refresh.Clear();
            for(int j=0;j<Pages.Length;j++){
                if(j==3||j==7)Add(nav,Pad(Box(B("#55FFFFFF"),null,18,1),4,0,4));
                int dest=Sections[j];bool selected=dest==CurrentSection();Brush c=selected?Ink:White;
                var b=Btn(Row(I(Icons[j],15,c),Pad(T(Pages[j],14,c,selected),7)),()=>Navigate(dest),selected?Yellow:Ghost,c,36,9);
                System.Windows.Automation.AutomationProperties.SetName(b,"导航 "+Pages[j]);
                b.ToolTip=Pages[j]+"    Ctrl+"+(j==6?8:j==7?7:j+1);Add(nav,b);
            }
            CompactNavigation();body.Content=BuildPage();
            body.ScrollToVerticalOffset(offset);RefreshUI();
            if(page==2&&current.Processes.Count==0)Read();
        }
    }
}
