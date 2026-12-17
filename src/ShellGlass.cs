using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

namespace Relay
{
    // Only the signed, unmodified TranslucentTB taskbar appearance component is
    // used. See ThirdParty for its license, exact matching sources and notices.
    internal sealed class ShellGlass : IDisposable
    {
        [ComImport,Guid("5bcf9150-c28a-4ef2-913c-4c3ea2f5ead0"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarAppearanceService
        {
            [PreserveSig] int SetTaskbarAppearance(IntPtr taskbar,int brush,uint color);
            [PreserveSig] int SetTaskbarBlur(IntPtr taskbar,uint color,float blurAmount);
            [PreserveSig] int ReturnTaskbarToDefaultAppearance(IntPtr taskbar);
            [PreserveSig] int SetTaskbarBorderVisibility(IntPtr taskbar,[MarshalAs(UnmanagedType.Bool)]bool visible);
            [PreserveSig] int RestoreAllTaskbarsToDefault();
            [PreserveSig] int RestoreAllTaskbarsToDefaultWhenProcessDies(uint pid);
        }
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate int GetAppearanceService(IntPtr taskbar,ref Guid iid,out IntPtr result);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string name,string title);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryEx(string name,IntPtr file,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)] static extern IntPtr GetProcAddress(IntPtr lib,string name);
        const string Digest="EE4051D9E1805DC9B940CAA77816423F9CBA31A9F9B5EA51DB840405D365D19C";
        static GetAppearanceService open;
        static GetAppearanceService AppearanceComponent(){
            if(open!=null)return open;
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RelayMonitor","Shell","2026.4-x64");
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,"ExplorerTAP.dll");
            if(!File.Exists(file)){
                string next=file+"."+Guid.NewGuid().ToString("N")+".new";
                try{
                    using(Stream src=Assembly.GetExecutingAssembly().GetManifestResourceStream("ExplorerTAP.dll"))
                    using(var target=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None))src.CopyTo(target);
                    File.Move(next,file);
                }finally{if(File.Exists(next))File.Delete(next);}
            }
            using(var handle=File.OpenRead(file))
            using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(handle)).Replace("-","")!=Digest)throw new InvalidDataException();
                var lib=LoadLibraryEx(file,IntPtr.Zero,0x800);
                if(lib==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                var method=GetProcAddress(lib,"InjectExplorerTAP");
                if(method==IntPtr.Zero)throw new EntryPointNotFoundException();
                open=(GetAppearanceService)Marshal.GetDelegateForFunctionPointer(method,typeof(GetAppearanceService));
            }
            return open;
        }
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly object gate=new object();
        // All XAML taskbars share one service in Explorer. The UI replaces
        // requests atomically; only the worker mutates retry times and status.
        sealed class Request
        {
            internal readonly int Transparency,Blur,Tone;
            internal volatile string Status;
            internal long Due;
            internal Request(int transparency,int blur,int tone,string status){
                Transparency=transparency;Blur=blur;Tone=tone;Status=status;
            }
        }
        readonly Dictionary<IntPtr,Request> targets=new Dictionary<IntPtr,Request>();
        readonly HashSet<IntPtr> applied=new HashSet<IntPtr>();
        readonly Stopwatch clock=Stopwatch.StartNew();
        Thread thread;
        IntPtr connected;
        bool stop,owns;
        ITaskbarAppearanceService api;
        internal string GetStatus(IntPtr taskbar){
            lock(gate){
                Request current;
                return targets.TryGetValue(taskbar,out current)?current.Status:"";
            }
        }
        internal void Remove(IntPtr taskbar){
            lock(gate){
                if(!stop&&targets.Remove(taskbar))wake.Set();
            }
        }
        internal void Set(IntPtr taskbar,int amount,int radius,int color,bool force=false){
            // The classic taskbar can also host XAML children (e.g. search).
            // Never load or start the Windows 11 material service on Windows 10.
            if(!PlatformSupport.IsWindows11||taskbar==IntPtr.Zero)return;
            lock(gate){
                if(stop)return;
                Request current;
                if(targets.TryGetValue(taskbar,out current)&&!force&&current.Transparency==amount&&
                   current.Blur==radius&&current.Tone==color)return;
                targets[taskbar]=new Request(amount,radius,color,current==null?"正在连接任务栏":current.Status);
                if(thread==null){
                    thread=new Thread(Worker){Name="RELAY Taskbar Material",IsBackground=true};
                    thread.SetApartmentState(ApartmentState.MTA);
                    thread.Start();
                }
                wake.Set();
            }
        }
        void Detach(bool restore=true){
            if(api!=null){
                try{if(restore&&owns&&connected==FindWindow("Shell_TrayWnd",null))api.RestoreAllTaskbarsToDefault();}catch{}
                try{Marshal.FinalReleaseComObject(api);}catch{}
            }
            api=null;owns=false;connected=IntPtr.Zero;
        }
        static void Require(int hresult) { if(hresult<0)Marshal.ThrowExceptionForHR(hresult); }
        internal static uint Tint(int transparency,int tone,bool lightTheme){
            bool light=tone==1||(tone==0&&lightTheme);
            int alpha=100-Math.Min(100,Math.Max(0,transparency));
            return (uint)Math.Round(255*alpha/100.0)<<24 | (light?0x00f6f7f5u:0x0024201du);
        }
        internal static bool LightTheme(){
            try{return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",1))!=0;}
            catch(Exception){return true;}
        }
        internal static bool OtherManager(){
            var processes=Process.GetProcessesByName("TranslucentTB");
            bool active=false;
            using(var me=Process.GetCurrentProcess()){
                foreach(var pr in processes)using(pr){try{if(me.SessionId==pr.SessionId)active=true;}catch{}}
            }
            return active;
        }
        string Connect(IntPtr window){
            if(window==IntPtr.Zero||window!=FindWindow("Shell_TrayWnd",null)||!TaskbarWindows.IsTray(window))
                return "等待系统任务栏";
            if(OtherManager())return "其他任务栏美化程序正在运行";
            Guid iid=typeof(ITaskbarAppearanceService).GUID;
            IntPtr raw;
            Require(AppearanceComponent()(window,ref iid,out raw));
            if(raw==IntPtr.Zero)return "正在连接任务栏";
            try{api=(ITaskbarAppearanceService)Marshal.GetTypedObjectForIUnknown(raw,typeof(ITaskbarAppearanceService));}
            finally{Marshal.Release(raw);}
            connected=window;
            using(var me=Process.GetCurrentProcess())Require(api.RestoreAllTaskbarsToDefaultWhenProcessDies((uint)me.Id));
            owns=true;
            return null;
        }
        static string Error(Exception e){
            return e is InvalidDataException?"任务栏组件完整性校验失败":"毛玻璃不可用  0x"+e.HResult.ToString("X8");
        }
        static bool Disconnected(Exception e){
            switch(unchecked((uint)e.HResult)){
                case 0x80010108: // RPC_E_DISCONNECTED
                case 0x80010007: // RPC_E_SERVER_DIED
                case 0x80010012: // RPC_E_SERVER_DIED_DNE
                case 0x800706BA: // RPC_S_SERVER_UNAVAILABLE
                case 0x800706BE: // RPC_S_CALL_FAILED
                    return true;
                default:return e is InvalidComObjectException;
            }
        }
        void Apply(IntPtr window,Request request){
            uint color=Tint(request.Transparency,request.Tone,request.Tone==0&&LightTheme());
            if(request.Blur==0)Require(api.SetTaskbarAppearance(window,1,color));
            else Require(api.SetTaskbarBlur(window,color,request.Blur/3f));
            Require(api.SetTaskbarBorderVisibility(window,false));
            request.Status="毛玻璃  "+request.Transparency+"%  /  "+request.Blur+" px";
        }
        long RestoreRemoved(Dictionary<IntPtr,Request> snapshot){
            long next=long.MaxValue;
            foreach(var window in new List<IntPtr>(applied)){
                if(snapshot.ContainsKey(window))continue;
                if(TaskbarWindows.IsTray(window)){
                    // The component restores fill and border separately.
                    try{
                        Require(api.ReturnTaskbarToDefaultAppearance(window));
                        Require(api.SetTaskbarBorderVisibility(window,true));
                    }catch(Exception e){
                        if(Disconnected(e))throw;
                        next=clock.ElapsedMilliseconds+3000;
                        continue;
                    }
                }
                applied.Remove(window);
            }
            return next;
        }
        long Update(IntPtr window,Request request,bool reconnected){
            if(!reconnected&&request.Due>clock.ElapsedMilliseconds)return request.Due;
            lock(gate){
                Request latest;
                if(stop||!targets.TryGetValue(window,out latest)||latest!=request)return long.MaxValue;
            }
            if(!TaskbarWindows.IsTray(window)){
                request.Status="等待系统任务栏";
                request.Due=clock.ElapsedMilliseconds+1500;
            }else{
                try{
                    applied.Add(window);
                    Apply(window,request);
                    // Each new XAML tree may still be attaching its brushes,
                    // even when Explorer has acknowledged our first request.
                    request.Due=reconnected||request.Due==0?clock.ElapsedMilliseconds+680:long.MaxValue;
                }catch(Exception e){
                    // Retry only this monitor unless the shared RPC connection died.
                    if(Disconnected(e))throw;
                    request.Status=Error(e);
                    request.Due=clock.ElapsedMilliseconds+5000;
                }
            }
            return request.Due;
        }
        void Worker(){
            int retry=Timeout.Infinite;
            try{
                for(;;){
                    wake.WaitOne(retry);
                    Dictionary<IntPtr,Request> snapshot;
                    lock(gate){
                        if(stop)return;
                        snapshot=new Dictionary<IntPtr,Request>(targets);
                    }
                    retry=Timeout.Infinite;
                    if(snapshot.Count==0){Detach();applied.Clear();continue;}
                    try{
                        IntPtr primary=FindWindow("Shell_TrayWnd",null);
                        if(connected!=primary)Detach(false);
                        bool first=api==null;
                        if(first){
                            string error=Connect(primary);
                            if(error!=null){
                                foreach(var request in snapshot.Values)request.Status=error;
                                retry=primary==IntPtr.Zero?1500:15000;
                                continue;
                            }
                        }
                        long next=RestoreRemoved(snapshot);
                        foreach(var pair in snapshot)next=Math.Min(next,Update(pair.Key,pair.Value,first));
                        if(next!=long.MaxValue)retry=(int)Math.Max(0,next-clock.ElapsedMilliseconds);
                        Thread.Sleep(30);
                    }catch(Exception e){
                        Detach(false);
                        foreach(var request in snapshot.Values)request.Status=Error(e);
                        retry=20000;
                    }
                }
            }finally{Detach();wake.Dispose();}
        }
        public void Dispose(){
            lock(gate){if(stop)return;stop=true;if(thread==null){wake.Dispose();return;}wake.Set();}
            if(thread!=Thread.CurrentThread)thread.Join(1000);
        }
    }
}
