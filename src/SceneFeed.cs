using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Relay
{
    // Collect only the glass-covered regions. Filter our glass surfaces in
    // this private reader, without changing their visibility to other apps.
    internal sealed class SceneFeed : IDisposable
    {
        [DllImport("user32.dll")]static extern int GetSystemMetrics(int metric);
        static bool Remote {get{return GetSystemMetrics(0x1000)!=0||GetSystemMetrics(0x2001)!=0;}}
        [StructLayout(LayoutKind.Sequential)] struct Bounds {internal int Left,Top,Right,Bottom;}
        delegate bool MonitorVisitor(IntPtr monitor,IntPtr dc,ref Bounds rect,IntPtr data);
        [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr hdc,IntPtr clip,MonitorVisitor visit,IntPtr context);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds b);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
        [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int which,out int flags,int size);

        static readonly List<SceneFeed> clients=new List<SceneFeed>();
        static Output worker;
        static readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        static readonly DispatcherTimer watch=new DispatcherTimer(DispatcherPriority.Background,ui);
        static readonly Stopwatch time=Stopwatch.StartNew();
        static bool scheduled,suspended,locked,ending;
        internal static volatile int Rate=30;
        internal static string Status{
            get{
                if(locked||suspended)return "已暂停";
                if(Remote)return "远程会话 · 兼容材质";
                int ready=0,visible=0;bool error=false;
                foreach(var f in clients){
                    if(f.bitmap!=null)ready++;
                    if(f.shown)visible++;
                    if(f.shown&&f.unavailable)error=true;
                }
                if(error)return "采样不可用 · 兼容材质";
                if(visible==0)return "待机";
                if(ready==visible)return "实时折射中";
                return ready>0?"部分区域已连接":"正在连接屏幕";
            }
        }
        static SceneFeed(){
            watch.Interval=TimeSpan.FromMilliseconds(280);
            watch.Tick+=delegate{Update();};
        }
        readonly IntPtr hwnd;
        readonly Action<BitmapSource> receive;
        readonly HwndSourceHook hook;
        HwndSource window;
        bool disposed,shown,unavailable;
        long retryDelay=3000;
        Bounds bounds;
        WriteableBitmap bitmap;
        long retry,stableAfter;
        readonly List<Piece> pieces=new List<Piece>();

        internal SceneFeed(IntPtr hwnd,Action<BitmapSource> frame){
            this.hwnd=hwnd;receive=frame;hook=WindowMessage;
            if(ending||hwnd==IntPtr.Zero)return;
            window=HwndSource.FromHwnd(hwnd);
            if(window!=null)window.AddHook(hook);
            if(clients.Count==0){
                SystemEvents.SessionSwitch+=Session;
                SystemEvents.PowerModeChanged+=Power;
                SystemEvents.DisplaySettingsChanged+=Displays;
                watch.Start();
            }
            clients.Add(this);
            Schedule();
        }
        IntPtr WindowMessage(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){
            if(message==0x0047||message==0x0018||message==0x02e0||message==0x007e)Schedule();
            return IntPtr.Zero;
        }
        static void Session(object sender,SessionSwitchEventArgs e){
            bool stop=e.Reason==SessionSwitchReason.SessionLock||e.Reason==SessionSwitchReason.ConsoleDisconnect||
                e.Reason==SessionSwitchReason.RemoteDisconnect||e.Reason==SessionSwitchReason.SessionLogoff;
            bool start=e.Reason==SessionSwitchReason.SessionUnlock||e.Reason==SessionSwitchReason.ConsoleConnect||
                e.Reason==SessionSwitchReason.RemoteConnect||e.Reason==SessionSwitchReason.SessionLogon;
            if(stop||start)ui.BeginInvoke(new Action(delegate{locked=stop;Reset();}));
        }
        static void Power(object sender,PowerModeChangedEventArgs e){
            if(e.Mode!=PowerModes.StatusChange)ui.BeginInvoke(new Action(delegate{suspended=e.Mode==PowerModes.Suspend;Reset();}));
        }
        static void Displays(object sender,EventArgs e){ui.BeginInvoke(new Action(Reset));}
        static void Reset(){
            if(worker!=null){worker.Stop();worker=null;}
            foreach(var c in clients.ToArray())c.ResetImage();
            Schedule();
        }
        static void Schedule(){
            if(scheduled||ending||ui.HasShutdownStarted)return;
            scheduled=true;
            ui.BeginInvoke(DispatcherPriority.Render,new Action(delegate{scheduled=false;Update();}));
        }
        bool Visible(){
            int flags;Bounds r;
            if(disposed||locked||suspended||Remote||SystemParameters.HighContrast||!IsWindowVisible(hwnd)||IsIconic(hwnd)||
                (DwmGetWindowAttribute(hwnd,14,out flags,4)==0&&flags!=0)||!GetWindowRect(hwnd,out r))return false;
            int w=r.Right-r.Left,h=r.Bottom-r.Top;
            if(w<2||h<2||(long)w*h>12000000)return false;
            if(!bounds.Equals(r)){
                if(bounds.Right-bounds.Left!=w||bounds.Bottom-bounds.Top!=h){
                    if(bounds.Right>bounds.Left)stableAfter=time.ElapsedMilliseconds+140;
                    ResetImage();
                }
                bounds=r;
            }
            return true;
        }
        void CaptureFailed(){
            ResetImage(true);
            retry=time.ElapsedMilliseconds+retryDelay;
            retryDelay=Math.Min(60000,retryDelay*3);
        }
        void ResetImage(bool failure=false){
            pieces.Clear();
            bool notify=bitmap!=null||failure&&!unavailable;
            unavailable=failure;bitmap=null;
            if(notify&&!disposed)receive(null);
        }

        // Each region is in physical virtual desktop coordinates, including
        // negative coordinates on displays to the left or above the primary.
        static void Update(){
            if(ending)return;
            var batch=new List<Piece>();
            long now=time.ElapsedMilliseconds;
            foreach(var c in clients.ToArray()){
                c.shown=c.Visible();
                if(!c.shown||now<c.retry){
                    c.ResetImage(c.shown||Remote);if(!c.shown)c.retry=0;continue;
                }
                if(now<c.stableAfter)continue;
                var next=new List<Piece>();
                Bounds b=c.bounds;
                EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr id,IntPtr dc,ref Bounds m,IntPtr data){
                    int x=Math.Max(b.Left,m.Left),y=Math.Max(b.Top,m.Top);
                    int w=Math.Min(b.Right,m.Right)-x,h=Math.Min(b.Bottom,m.Bottom)-y;
                    if(w<=0||h<=0)return true;
                    var region=new Int32Rect(x,y,w,h);
                    var dest=new Int32Rect(x-b.Left,y-b.Top,w,h);
                    Piece piece=null;
                    foreach(var p in c.pieces)
                        if(p.region==region&&p.dest==dest){piece=p;break;}
                    if(piece==null)piece=new Piece(c,region,dest);
                    next.Add(piece);
                    batch.Add(piece);
                    return true;
                },IntPtr.Zero);
                if(next.Count==0){c.ResetImage();continue;}
                int area=0;
                foreach(var item in next)area+=item.region.Width*item.region.Height;
                if(area<(b.Right-b.Left)*(b.Bottom-b.Top)&&c.bitmap!=null&&
                    (next.Count!=c.pieces.Count||!c.pieces.Contains(next[0])))c.ResetImage();
                c.pieces.Clear();c.pieces.AddRange(next);
            }
            if(batch.Count==0){
                if(worker!=null){worker.Stop();worker=null;}
                return;
            }
            if(worker==null)worker=new Output();
            worker.Request(batch);
        }
        void Present(Piece piece,byte[] data){
            if(disposed||!pieces.Contains(piece))return;
            if(data==null){CaptureFailed();Schedule();return;}
            retryDelay=3000;unavailable=false;
            if(bitmap==null)bitmap=new WriteableBitmap(bounds.Right-bounds.Left,bounds.Bottom-bounds.Top,96,96,PixelFormats.Pbgra32,null);
            bitmap.WritePixels(piece.dest,data,piece.dest.Width*4,0);
            receive(bitmap);
        }
        internal static void Shutdown(){
            ending=true;
            foreach(var f in clients.ToArray())f.Dispose();
            Reset();
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;
            if(window!=null&&!window.IsDisposed)window.RemoveHook(hook);
            window=null;ResetImage();clients.Remove(this);
            if(clients.Count==0){
                locked=suspended=false;watch.Stop();
                SystemEvents.SessionSwitch-=Session;
                SystemEvents.PowerModeChanged-=Power;
                SystemEvents.DisplaySettingsChanged-=Displays;
                Reset();
            }else Schedule();
        }

        sealed class Piece{
            internal readonly Int32Rect region,dest;
            internal readonly SceneFeed owner;
            internal Piece(SceneFeed f,Int32Rect a,Int32Rect d){owner=f;region=a;dest=d;}
        }

        // The sampler owns its private control, on a dedicated thread. A restart
        // can overlap teardown of a previous worker, so serialize native lifetimes.
        sealed class Output{
            static readonly object gate=new object();
            readonly AutoResetEvent wake=new AutoResetEvent(false);
            readonly AutoResetEvent painted=new AutoResetEvent(false);
            volatile Piece[] request;
            volatile bool done;
            Thread thread;
            internal void Request(List<Piece> pieces){
                var prev=request;
                bool same=prev!=null&&prev.Length==pieces.Count;
                for(int i=0;same&&i<prev.Length;i++)same=prev[i]==pieces[i];
                if(same)return;
                request=pieces.ToArray();
                if(thread==null){
                    thread=new Thread(Run){IsBackground=true,Name="RELAY · Live glass"};
                    thread.SetApartmentState(ApartmentState.STA);
                    thread.Start();
                }else lock(this){if(!done)wake.Set();}
            }
            internal void Stop(){
                lock(this){if(done)return;done=true;wake.Set();painted.Set();}
            }
            void Run(){
                try{
                    lock(gate){
                        if(done)return;
                        using(var source=new GlassWorker())Pump(source);
                    }
                }catch(Exception ex){
                    if(done)return;
                    Trace.WriteLine("Live glass source: "+ex.GetType().Name+" "+ex.HResult);
                    if(!ui.HasShutdownStarted)ui.BeginInvoke(new Action(delegate{
                        if(worker!=this)return;
                        worker=null;
                        foreach(var p in request)p.owner.Present(p,null);
                        Schedule();
                    }));
                }finally{lock(this){done=true;wake.Dispose();painted.Dispose();}}
            }
            void Pump(GlassWorker source){
                Piece[] last=null;
                byte[][] pixels=null;
                int[] changed=null;
                long next=0;
                bool interrupted=false;
                var filtered=new List<IntPtr>();
                while(!done){
                    int wait=(int)(next-time.ElapsedMilliseconds);
                    if(wait>0)wake.WaitOne(wait);
                    if(done)return;
                    var list=request;
                    var previous=last;
                    bool fresh=list!=last;
                    bool resized=last==null||last.Length!=list.Length;
                    if(fresh){
                        if(resized){
                            Array.Resize(ref pixels,list.Length);
                            changed=new int[list.Length];
                        }
                        var handles=new List<IntPtr>();
                        for(int i=0;i<list.Length;i++){
                            if(!handles.Contains(list[i].owner.hwnd))handles.Add(list[i].owner.hwnd);
                            if(!resized&&(list[i].region.Width!=last[i].region.Width||
                                list[i].region.Height!=last[i].region.Height))resized=true;
                            int n=checked(list[i].region.Width*list[i].region.Height*4);
                            if(pixels[i]==null||pixels[i].Length!=n){pixels[i]=new byte[n];}
                        }
                        if(filtered.Count!=handles.Count||!filtered.TrueForAll(handles.Contains)){
                            source.Filter(handles.ToArray());
                            filtered=handles;
                        }
                        if(resized){
                            var areas=new Int32Rect[list.Length];
                            for(int i=0;i<list.Length;i++)areas[i]=list[i].region;
                            source.Layout(areas);
                        }
                        last=list;
                    }
                    next=time.ElapsedMilliseconds+(1000/Math.Max(15,Math.Min(Rate,60)));
                    bool any=false;
                    for(int i=0;i<list.Length;i++){
                        if(done||list!=request)break;
                        // Moving the small widget must not force a stationary
                        // full-size panel through the pipe again. Resync after
                        // a discarded partial batch, whose child cache advanced.
                        bool force=interrupted||resized||list[i]!=previous[i];
                        changed[i]=source.Read(i,list[i].region,pixels[i],force);
                        any|=changed[i]!=0;
                    }
                    interrupted=list!=request;
                    if(!any||done||interrupted)continue;
                    if(ui.HasShutdownStarted)return;
                    ui.BeginInvoke(DispatcherPriority.Render,new Action(delegate{
                        try{
                            if(!done)for(int i=0;i<list.Length;i++)if(changed[i]!=0)list[i].owner.Present(list[i],changed[i]==1?pixels[i]:null);
                        }finally{if(!done)painted.Set();}
                    }));
                    painted.WaitOne();
                }
            }
        }
    }
}
