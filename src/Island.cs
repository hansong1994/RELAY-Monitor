using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Screen=System.Windows.Forms.Screen;
using RectPx=System.Drawing.Rectangle;

namespace Relay
{
    internal sealed class IslandWindow : Window
    {
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr WindowBits(IntPtr h,int n);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern IntPtr WindowBits(IntPtr h,int n,IntPtr value);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,int flags);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,[Out]int[] rc);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder name,int length);
        internal readonly IslandFace Face;
        internal readonly LyricFace Lyrics;
        IslandMaterial Material {get{return Lyrics!=null?Lyrics.Surface:Face.Surface;}}
        IntPtr handle;
        bool disposed;
        SceneFeed feed;
        Prefs preferences;
        internal bool HasLive{get{return Material.HasLive;}}
        internal void Apply(Prefs prefs){
            preferences=prefs;Material.Set(prefs);SyncFeed();
        }
        void SyncFeed(){
            var p=preferences;
            bool run=!disposed&&IsVisible&&IsLoaded&&handle!=IntPtr.Zero&&p!=null&&p.IslandOn&&
                p.IslandGlass&&p.Liquid&&p.LiveGlass&&p.Refraction>0&&p.IslandTint<100&&
                !SystemParameters.HighContrast&&RenderCapability.IsPixelShaderVersionSupported(3,0);
            if(run){
                if(feed==null)feed=new SceneFeed(handle,Material.Live);
            }else if(feed!=null){
                feed.Dispose();feed=null;Material.Live(null);
            }
        }
        internal IslandWindow(bool lyric=false){
            if(lyric)Lyrics=new LyricFace();else Face=new IslandFace();
            Title=lyric?"RELAY · 同步歌词":"RELAY · 灵动岛";
            ShowInTaskbar=false;ShowActivated=false;Focusable=false;Topmost=true;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;Background=Brushes.Transparent;
            WindowStartupLocation=WindowStartupLocation.Manual;
            Left=0;Top=0;Width=IslandFace.W;Height=IslandFace.H;
            IsHitTestVisible=false;
            Content=new Viewbox{Child=lyric?(UIElement)Lyrics:Face,Stretch=Stretch.Uniform};
            SourceInitialized+=delegate{
                handle=new WindowInteropHelper(this).Handle;
                // WS_EX_NOACTIVATE | TOOLWINDOW | TRANSPARENT. The underlying
                // tab strip and title bar must keep receiving pointer input.
                WindowBits(handle,-20,new IntPtr((WindowBits(handle,-20).ToInt64()|0x080000A0L)&~0x40000L));
                HwndSource.FromHwnd(handle).AddHook(Message);
            };
            Loaded+=delegate{SyncFeed();};
            IsVisibleChanged+=delegate{SyncFeed();};
            Closed+=delegate{disposed=true;SyncFeed();handle=IntPtr.Zero;preferences=null;};
        }
        IntPtr Message(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){
            if(msg==0x84){handled=true;return new IntPtr(-1);}
            if(msg==0x21){handled=true;return new IntPtr(3);}
            if(msg==0x112&&(w.ToInt64()&0xfff0)==0xf020)handled=true;
            return IntPtr.Zero;
        }
        static bool Full(RectPx rect){
            var h=GetForegroundWindow();
            var b=new int[4];
            if(h==IntPtr.Zero||!GetWindowRect(h,b)||b[0]>rect.Left||b[1]>rect.Top||b[2]<rect.Right||b[3]<rect.Bottom)return false;
            var c=new StringBuilder(96);GetClassName(h,c,c.Capacity);
            var name=c.ToString();
            return name!="Progman"&&name!="WorkerW"&&name!="Shell_TrayWnd"&&name!="Shell_SecondaryTrayWnd";
        }
        internal void Place(Prefs p){
            if(disposed)return;
            var screen=Screen.PrimaryScreen;
            if(!p.IslandOn||screen==null||p.IslandHideFull&&Full(screen.Bounds)){
                if(IsVisible)Hide();return;
            }
            if(handle==IntPtr.Zero)new WindowInteropHelper(this).EnsureHandle();
            double dpi=Math.Max(96u,GetDpiForWindow(handle))/96d;
            var area=screen.Bounds;
            double scale=Math.Min(p.IslandScale/100d,(area.Width-8)/(dpi*IslandFace.W));
            int width=(int)Math.Round(scale*IslandFace.W*dpi),height=(int)Math.Round(scale*IslandFace.H*dpi);
            if(width<8||height<2)return;
            int x=area.Left+(area.Width-width)/2;
            int y=Math.Min(area.Bottom-height,screen.WorkingArea.Top+(int)Math.Round(p.IslandInset*dpi));
            if(Lyrics!=null)y=Math.Min(area.Bottom-height,y+height+(int)Math.Round(5*scale*dpi));
            var rc=new int[4];
            if(IsIconic(handle))WindowState=WindowState.Normal;
            if(!IsVisible||!GetWindowRect(handle,rc)||rc[0]!=x||rc[1]!=y||rc[2]!=x+width||rc[3]!=y+height){
                Width=width/dpi;Height=height/dpi;Left=x/dpi;Top=y/dpi;
                if(!IsVisible)Show();
                SetWindowPos(handle,new IntPtr(-1),x,y,width,height,0x0210);
            }
        }
    }

    internal partial class Main
    {
        IslandWindow island;
        IslandFace islandPreview;
        Action<string,List<PeripheralBattery>> islandHighlight;
        string islandKey;
        IslandBattery islandPower=IslandBattery.Read();
        DispatcherTimer islandCycle, islandWatch;
        string[] islandPlaylist=new string[0];
        string[] AvailableIslandSlots(){
            return IslandReading.Available(p,islandPower,IslandBatteries());
        }
        IslandReading CurrentIslandReading(List<PeripheralBattery> devices=null){
            if(devices==null&&(islandKey==null||IslandReading.Category(islandKey)=="peripherals"))devices=IslandBatteries();
            string key=islandKey??IslandReading.Available(p,islandPower,devices)[0];
            return IslandReading.From(key,current,islandPower,paused,failed,devices);
        }
        internal void ConfigureIsland(bool restart=false){
            if(closing)return;
            if(islandCycle==null){
                islandCycle=new DispatcherTimer(DispatcherPriority.Normal);
                islandCycle.Tick+=delegate{StepIsland(1,false);};
                islandWatch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(850)};
                islandWatch.Tick+=delegate{
                    if(closing)return;
                    if(island!=null)island.Place(p);
                    if(lyricWindow!=null&&lyricShown)lyricWindow.Place(p);
                    var previous=islandPower;
                    islandPower=IslandBattery.Read();
                    if(previous.HasBattery!=islandPower.HasBattery)ConfigureIsland();
                    // A pinned clock stays current even at long sensor intervals.
                    else if(islandKey=="battery"||islandKey=="weather")DrawIsland();
                };
            }
            if(!p.IslandOn&&island!=null){island.Hide();island.Close();island=null;}
            if(p.IslandOn&&island==null)island=new IslandWindow();
            islandPlaylist=AvailableIslandSlots();
            if(!islandPlaylist.Contains(islandKey)){islandKey=islandPlaylist[0];restart=true;}
            if(island!=null||islandPreview!=null)PaintAvatar();
            if(island!=null){island.Place(p);island.Apply(p);}
            if(islandPreview!=null)islandPreview.Surface.Set(p);
            ConfigureLyrics();
            bool run=p.IslandOn||((page==10||page==11)&&IsVisible);
            islandWatch.IsEnabled=run;
            var duration=TimeSpan.FromSeconds(p.IslandSeconds);
            if(restart||islandCycle.Interval!=duration){islandCycle.Stop();islandCycle.Interval=duration;}
            islandCycle.IsEnabled=run&&!paused&&islandPlaylist.Length>1;
            DrawIsland();
        }
        void StepIsland(int step,bool manual){
            if(closing||paused||islandPlaylist.Length==0)return;
            int pos=Array.IndexOf(islandPlaylist,islandKey);
            string previous=islandKey;
            islandKey=islandPlaylist[(pos+islandPlaylist.Length+step)%islandPlaylist.Length];
            if(p.RandomAvatarOnCycle&&islandKey!=previous)ShufflePortrait(false);
            if(manual&&islandCycle.IsEnabled){islandCycle.Stop();islandCycle.Start();}
            DrawIsland();
        }
        void DrawIsland(){
            if(closing||islandKey==null||(island==null&&islandPreview==null))return;
            var devices=islandHighlight==null?null:IslandBatteries();
            var reading=CurrentIslandReading(devices);
            if(island!=null){island.Face.Display(reading,true);}
            if(islandPreview!=null){islandPreview.Display(reading,true);}
            if(islandHighlight!=null)islandHighlight(islandKey,devices);
        }
        void LeaveIslandPage(){
            islandPreview=null;islandHighlight=null;lyricPreview=null;lyricChanged=null;
            if(!p.IslandOn&&islandWatch!=null){islandWatch.Stop();islandCycle.Stop();}
        }
        void StopIsland(){
            StopLyrics();LeaveIslandPage();
            if(islandWatch!=null){islandWatch.Stop();islandCycle.Stop();}
            if(island!=null){island.Close();island=null;}
        }
    }
}
