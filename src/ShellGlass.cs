using System;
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
        Thread thread;
        IntPtr target,connected;
        int transparency,blur,tone,serial;
        bool stop,owns;
        ITaskbarAppearanceService api;
        internal volatile string Status="";
        internal void Set(IntPtr taskbar,int amount,int radius,int color,bool force=false){
            // The classic taskbar can also host XAML children (e.g. search).
            // Never load or start the Windows 11 material service on Windows 10.
            if(!PlatformSupport.IsWindows11)return;
            lock(gate){
                if(stop)return;
                if(target==taskbar&&transparency==amount&&blur==radius&&tone==color&&!force)return;
                if(target==IntPtr.Zero&&taskbar!=IntPtr.Zero)Status="正在连接任务栏";
                target=taskbar; transparency=amount;blur=radius;tone=color;serial++;
                if(thread==null){
                    if(target==IntPtr.Zero)return;
                    thread=new Thread(Worker){Name="RELAY Taskbar Material",IsBackground=true};
                    thread.SetApartmentState(ApartmentState.MTA);
                    thread.Start();
                }
                wake.Set();
            }
        }
        void Detach(){
            if(api!=null){
                try{if(owns&&connected==FindWindow("Shell_TrayWnd",null))api.RestoreAllTaskbarsToDefault();}catch{}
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
        bool Connect(IntPtr window){
            if(window==IntPtr.Zero||window!=FindWindow("Shell_TrayWnd",null))return false;
            if(OtherManager()){Status="其他任务栏美化程序正在运行";return false;}
            Guid iid=typeof(ITaskbarAppearanceService).GUID;
            IntPtr raw;
            Require(AppearanceComponent()(window,ref iid,out raw));
            if(raw==IntPtr.Zero)return false;
            try{api=(ITaskbarAppearanceService)Marshal.GetTypedObjectForIUnknown(raw,typeof(ITaskbarAppearanceService));}
            finally{Marshal.Release(raw);}
            connected=window;
            using(var me=Process.GetCurrentProcess())Require(api.RestoreAllTaskbarsToDefaultWhenProcessDies((uint)me.Id));
            owns=true;
            return true;
        }
        void Worker(){
            int retry=-1;
            try{
                for(;;){
                    wake.WaitOne(retry);
                    IntPtr window;int alpha,radius,color,revision;
                    lock(gate){
                        if(stop)return;
                        window=target;alpha=transparency;radius=blur;color=tone;revision=serial;
                    }
                    retry=-1;
                    if(connected!=window)Detach();
                    if(window==IntPtr.Zero){Status="";continue;}
                    try{
                        bool first=api==null;
                        if(first&&!Connect(window)){retry=15000;continue;}
                        lock(gate){if(stop)return;if(serial!=revision)continue;}
                        uint abgr=Tint(alpha,color,color==0&&LightTheme());
                        if(radius==0)Require(api.SetTaskbarAppearance(window,1,abgr));
                        else Require(api.SetTaskbarBlur(window,abgr,radius/3f));
                        Require(api.SetTaskbarBorderVisibility(window,false));
                        Status="毛玻璃  "+alpha+"%  /  "+radius+" px";
                        // The shell can still be attaching XAML elements on initial activation.
                        if(first)retry=680;
                        Thread.Sleep(30);
                    }catch(Exception e){
                        Detach();
                        Status=e is InvalidDataException?"任务栏组件完整性校验失败":"毛玻璃不可用  0x"+e.HResult.ToString("X8");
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
