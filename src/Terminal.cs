using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Pixels=System.Drawing.Rectangle;
using Forms=System.Windows.Forms;

namespace Relay {
    internal partial class Main {
        Terminal terminal;
        BitmapSource atlas;
        List<StartApp> catalog;
        List<string> popular=new List<string>();
        BitmapSource userPicture;
        DateTime lastScan,accountScan;
        bool readingAccount,ranking;
        void LoadAccount(){
            if(test||readingAccount||!p.TerminalPortrait||(DateTime.UtcNow-accountScan).TotalSeconds<60)return;
            readingAccount=true;
            MenuWorker(delegate{
                var image=AccountPortrait.Load(192);
                Dispatcher.BeginInvoke(new Action(delegate{
                    accountScan=DateTime.UtcNow;readingAccount=false;userPicture=image;
                    if(terminal!=null)terminal.SetAccount();
                }));
            });
        }
        void RecordLaunch(string id){
            if(!p.TerminalFrequent||!TerminalUsage.TrackingAllowed)return;
            int count;p.TerminalRuns.TryGetValue(id,out count);
            p.TerminalRuns[id]=Math.Min(1000000,count+1);
            if(p.TerminalRuns.Count>512)p.TerminalRuns.Remove(p.TerminalRuns.Where(a=>a.Key!=id).OrderBy(a=>a.Value).First().Key);
            Changed();RankApps();
        }
        void RankApps(){
            if(catalog==null||closing||ranking||!p.TerminalFrequent||test)return;
            var apps=catalog;var saved=new Dictionary<string,int>(p.TerminalRuns);
            ranking=true;
            MenuWorker(delegate{
                var ids=new List<string>();
                try{ids=TerminalUsage.Rank(apps,saved);}catch{}
                Dispatcher.BeginInvoke(new Action(delegate{
                    ranking=false;
                    if(catalog!=apps){RankApps();return;}
                    popular=ids;
                    if(terminal!=null)terminal.DrawPieces();
                }));
            });
        }
        bool drawingAtlas,scanning;
        readonly Dictionary<string,BitmapSource> menuIcons=new Dictionary<string,BitmapSource>();
        readonly Dictionary<string,List<Border>> iconRequests=new Dictionary<string,List<Border>>();
        readonly Queue<StartApp> iconQueue=new Queue<StartApp>();
        bool loadingIcon;

        static void MenuWorker(ThreadStart job){
            var thread=new Thread(job){IsBackground=true};
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        void WarmAtlas(){
            if(atlas!=null||drawingAtlas||closing)return;
            drawingAtlas=true;
            MenuWorker(delegate{
                BitmapSource art=null;
                try{art=TerminalAtlas.Create();}catch{}
                Dispatcher.BeginInvoke(new Action(delegate{
                    drawingAtlas=false;atlas=art;
                    if(terminal!=null)terminal.SetMap();
                }));
            });
        }
        void LoadCatalog(){
            if(scanning||closing||catalog!=null&&(DateTime.UtcNow-lastScan).TotalSeconds<45)return;
            scanning=true;
            MenuWorker(delegate{
                List<StartApp> found=null;
                try{found=StartApps.All();}catch{}
                Dispatcher.BeginInvoke(new Action(delegate{
                    scanning=false;
                    if(found!=null){
                        catalog=found;lastScan=DateTime.UtcNow;RankApps();
                        foreach(var id in menuIcons.Keys.Except(found.Select(a=>a.Id)).ToArray())menuIcons.Remove(id);
                    }
                    if(terminal!=null)terminal.Populate();
                }));
            });
        }
        static void PlaceIcon(Border holder,BitmapSource image){
            if(image!=null)holder.Child=new Image{Source=image,Stretch=Stretch.Uniform};
        }
        void ResolveIcon(Border holder,StartApp app){
            BitmapSource image;
            if(menuIcons.TryGetValue(app.Id,out image)){PlaceIcon(holder,image);return;}
            List<Border> waiting;
            if(!iconRequests.TryGetValue(app.Id,out waiting)){
                iconRequests[app.Id]=waiting=new List<Border>();
                iconQueue.Enqueue(app);
            }
            waiting.Add(holder);
            if(!loadingIcon)NextIcons();
        }
        void NextIcons(){
            loadingIcon=iconQueue.Count>0&&!closing;if(!loadingIcon)return;
            var batch=new List<StartApp>();
            while(batch.Count<6&&iconQueue.Count>0)batch.Add(iconQueue.Dequeue());
            MenuWorker(delegate{
                var icons=batch.Select(a=>a.LoadIcon(96)).ToArray();
                Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    for(int i=0;i<icons.Length;i++){
                        string id=batch[i].Id;
                        menuIcons[id]=icons[i];
                        List<Border> holders;
                        if(iconRequests.TryGetValue(id,out holders))
                            foreach(var h in holders)PlaceIcon(h,icons[i]);
                        iconRequests.Remove(id);
                    }
                    NextIcons();
                }));
            });
        }
        // The active sheet and the native taskbar window are the same window
        // while open. Only the latter survives a dismissal, minimized.
        Terminal nativeTerminal;
        bool nativeUnavailable;
        void SyncNativeLauncher(){
            if(closing)return;
            if(!p.LauncherOn||!p.NativeLauncher){
                nativeUnavailable=false;
                if(nativeTerminal!=null)StopTerminal();
                return;
            }
            if(nativeTerminal!=null||nativeUnavailable)return;
            if(terminal!=null)terminal.Close();
            try{
                var sheet=new Terminal(this,true);
                nativeTerminal=sheet;
                sheet.Show();
            }catch(Exception){
                nativeUnavailable=true;
                StopTerminal();
                Notify("系统图标暂不可用，已改用悬浮按钮");
            }
        }
        void StopTerminal(){
            var sheet=nativeTerminal??terminal;
            nativeTerminal=null;
            if(sheet!=null)sheet.Close();
        }
        void ReleaseMenu(Terminal sheet){
            if(terminal!=sheet)return;
            terminal=null;iconQueue.Clear();iconRequests.Clear();
        }
        void OpenTerminal(){ToggleLauncher(bar==null?Pixels.Empty:bar.LauncherBounds);}
        void ToggleLauncher(Pixels anchor){
            if(closing)return;
            if(terminal!=null){terminal.Dismiss();return;}
            ShowTerminal();
        }
        internal void ShowTerminal(){
            if(closing)return;
            if(terminal!=null){terminal.Activate();terminal.FocusMenu();return;}
            if(nativeTerminal!=null){
                nativeTerminal.WindowState=WindowState.Normal;
                nativeTerminal.Activate();
                nativeTerminal.FocusSearch();
                return;
            }
            var sheet=new Terminal(this,false);
            sheet.Show();
            if(sheet.IsVisible){sheet.Activate();sheet.FocusSearch();}
        }

        internal sealed partial class Terminal:Window {
            const double W=1040,D=600;
            readonly Main host;
            readonly Grid canvas=new Grid{Width=W,Height=D,ClipToBounds=true};
            readonly Grid home=new Grid(), drawer=new Grid(), pins=new Grid();
            readonly TextBox search=new TextBox();
            readonly Border terrain=new Border();
            readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            TextBlock cpu,gpuText,ram,clock,date,up;
            Border portrait;
            readonly Grid pieces=new Grid();
            internal static Rect Fit(Rect area,int size){
                double fit=Math.Min(area.Width/W,area.Height/D)*Math.Max(50,Math.Min(size,98))/100;
                double w=Math.Floor(W*fit),h=Math.Floor(D*fit);
                return new Rect(Math.Round(area.Left+(area.Width-w)*.5),Math.Round(area.Top+(area.Height-h)*.5),w,h);
            }
            void ResizeToWorkArea(){
                var box=Fit(SystemParameters.WorkArea,host.p.TerminalScale);
                if(Width!=box.Width||Height!=box.Height||Left!=box.Left||Top!=box.Top){
                    Width=box.Width;Height=box.Height;Left=box.Left;Top=box.Top;
                }
            }
            internal void SetAccount(){
                if(host.p.TerminalPortrait&&host.userPicture!=null){
                    portrait.Child=null;portrait.Background=new ImageBrush(host.userPicture){Stretch=Stretch.UniformToFill};
                }else{
                    portrait.Background=Ink;
                    var outline=I("\uE77B",26,White);outline.HorizontalAlignment=System.Windows.HorizontalAlignment.Center;
                    portrait.Child=outline;
                }
            }
            bool dismissed, built, orbit;
            bool Motion { get { return orbit && host.p.TerminalMotion && !host.test &&
                SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }
            readonly bool native;
            internal Terminal(Main main,bool nativeMode){
                host=main;native=nativeMode;
                Title="RELAY · 个人终端";WindowStyle=WindowStyle.None;ShowInTaskbar=native;
                ResizeMode=native?ResizeMode.CanMinimize:ResizeMode.NoResize;
                Topmost=true;Background=Ghost;FontFamily=Ya;
                if(native){
                    // A normal unowned app window lets Explorer handle reordering,
                    // pinning and relaunch with the installed Relay.exe shortcut.
                    Icon=host.Icon;
                    ShowActivated=false;
                    WindowState=WindowState.Minimized;
                }
                WindowChrome.SetWindowChrome(this,new WindowChrome{GlassFrameThickness=new Thickness(-1),CaptionHeight=0,
                    ResizeBorderThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
                ResizeToWorkArea();
                Content=new Viewbox{Child=canvas,Stretch=Stretch.Uniform};
                TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
                timer.Tick+=delegate{ResizeToWorkArea();Refresh();};
                if(!native)Resume();
                SourceInitialized+=delegate{ApplyMenuGlass();};
                Loaded+=delegate{
                    if(WindowState==WindowState.Minimized)return;
                    ApplyMenuGlass();FocusSearch();
                };
                PreviewKeyDown+=Keys;
                canvas.MouseMove+=AimCamera;
                canvas.MouseLeave+=delegate{if(orbit)AimAt(new Vector());};
                StateChanged+=delegate{
                    if(!native||dismissed||host.closing)return;
                    if(WindowState==WindowState.Minimized){
                        timer.Stop();HideFlyout(false);StopScene();
                        WidgetBlur.Apply(this,0);
                        host.ReleaseMenu(this);
                        if(built){
                            browse=editing=false;assign=null;slot=-1;cursorIndex=0;
                            search.Clear();drawer.Children.Clear();results.Clear();
                        }
                    }else if(host.nativeTerminal==this){
                        ApplyMenuGlass();Resume();
                        Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
                            if(!dismissed&&IsActive&&host.terminal==this)FocusMenu();
                        }));
                    }
                };
                Deactivated+=delegate{
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                        if(!dismissed&&!IsActive&&host.terminal==this)Dismiss();
                    }));
                };
                Closing+=(s,e)=>{
                    // A taskbar close or Alt+F4 dismisses the menu. Turning it off
                    // in settings and quitting RELAY actually destroy the HWND.
                    if(native&&!host.closing&&host.nativeTerminal==this){
                        e.Cancel=true;Dismiss();
                    }
                };
                Closed+=delegate{
                    dismissed=true;timer.Stop();HideFlyout(false);StopScene();host.ReleaseMenu(this);
                    if(host.nativeTerminal==this)host.nativeTerminal=null;
                };
            }
            void ApplyMenuGlass(){
                if(WindowState==WindowState.Minimized)return;
                // The backdrop samples through the compositor. Its strength is
                // independent of the WPF illustration and menu opacity.
                int amount=host.p.TerminalBlur;
                if(PlatformSupport.IsWindows10){
                    // Keep menu labels readable even with a fully transparent
                    // illustration if Windows declines to composite the glass.
                    Background=WidgetBlur.Apply(this,amount)&&!SystemParameters.HighContrast?Ghost:Dark;
                    return;
                }
                Glass.Apply(this,0,0);
                if(!WidgetBlur.Apply(this,amount)&&amount>0)
                    Glass.Apply(this,1,(int)Math.Round(32*BackdropOpacity(host.p)));
            }
            internal void UpdateMenuAppearance(){
                UpdateMaterials();
                if(IsLoaded&&WindowState!=WindowState.Minimized)ApplyMenuGlass();
            }
            void UpdateMaterials(){
                scenery.Opacity=BackdropOpacity(host.p);
                artFrost.Radius=host.p.TerminalBlur*.6;
                menuBackdrop.Effect=host.p.TerminalBlur==0?null:artFrost;
                if(!orbit)UpdateContrast(identity);
                UpdateContrast(canvas);UpdateContrast(home);
                if(drawer.Visibility==Visibility.Visible)UpdateContrast(drawer);
            }
            void Resume(){
                if(host.terminal==this||dismissed||host.closing)return;
                host.terminal=this;
                host.WarmAtlas();host.LoadCatalog();host.LoadAccount();
                ResizeToWorkArea();
                if(!built||orbit!=host.p.TerminalOrbit){
                    if(built)ClearScene();
                    orbit=host.p.TerminalOrbit;
                    Build();built=true;
                }
                else{menuBackdrop.Background=host.artwork.Cover(false,true);SetMap();}
                // Both the persistent taskbar window and new floating popups
                // read the latest setting without replacing their native handle.
                UpdateMaterials();
                Populate();SetAccount();Refresh();
                if(!host.test)timer.Start();
                if(orbit)StartScene();
                else if(!host.test&&SystemParameters.ClientAreaAnimation){
                    var shift=new TranslateTransform();
                    canvas.RenderTransform=shift;
                    shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(12,0,TimeSpan.FromMilliseconds(155)){EasingFunction=new QuadraticEase()});
                    canvas.BeginAnimation(OpacityProperty,new DoubleAnimation(.6,1,TimeSpan.FromMilliseconds(145)));
                }
            }
            internal void Dismiss(){
                if(dismissed)return;
                if(native)WindowState=WindowState.Minimized;
                else Close();
            }
            internal void FocusSearch(){search.Focus();Keyboard.Focus(search);}
            void Refresh(){
                var now=DateTime.Now;
                clock.Text=now.ToString("HH:mm");date.Text=now.ToString("yyyy.MM.dd");
                cpu.Text=host.Val("cpu",true);gpuText.Text=host.Val("gpu",true);ram.Text=host.Val("ram",true);
                up.Text=host.paused?"监测已暂停":"运行时间   "+host.Val("uptime",true);
                if(orbit){UpdateOrbit();if(home.Visibility==Visibility.Visible)TickRail();}
            }
            void Go(Action action){
                Dismiss();
                try{action();}catch(Exception){
                    MessageBox.Show("Windows 无法打开该项目。请检查应用是否仍然可用，或重新固定入口。","RELAY · 个人终端",MessageBoxButton.OK,MessageBoxImage.Information);
                }
            }
            void PanelPage(int page){Go(delegate{host.Reveal();host.Navigate(page);});}
        }
    }
}
