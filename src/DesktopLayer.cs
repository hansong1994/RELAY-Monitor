using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Relay
{
    internal sealed class DesktopLayer
    {
        [StructLayout(LayoutKind.Sequential)]struct Placement{
            public IntPtr Window,After;public int X,Y,Width,Height;public uint Flags;
        }
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr ReadStyle(IntPtr h,int key);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern IntPtr SetStyle(IntPtr h,int key,IntPtr value);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int width,int height,uint options);
        [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr h,IntPtr region,bool redraw);
        [DllImport("gdi32.dll")]static extern IntPtr CreateRoundRectRgn(int l,int t,int r,int b,int w,int h);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int v,int size);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds r);
        [StructLayout(LayoutKind.Sequential)]struct Bounds{public int L,T,R,B;}
        readonly Window host;
        IntPtr handle;
        bool pinned, queued;
        public DesktopLayer(Window w,bool onTop)
        {
            host=w;pinned=onTop;
            w.SourceInitialized+=delegate{
                handle=new WindowInteropHelper(w).Handle;
                HwndSource.FromHwnd(handle).AddHook(Hook);
                long style=ReadStyle(handle,-20).ToInt64();
                SetStyle(handle,-20,new IntPtr((style|0x08000080L)&~0x40000L));
                Pin(pinned);Round();
            };
            w.IsVisibleChanged+=delegate{if(w.IsVisible){Pin(pinned);Schedule();}};
            w.SizeChanged+=delegate{Schedule();};
            // WindowChrome updates the DWM frame and can clear the region after
            // the first layout pass. Clip the foreground once that update is done.
            w.Loaded+=delegate{Schedule();};
            w.ContentRendered+=delegate{Schedule();};
            w.Closed+=delegate{handle=IntPtr.Zero;};
        }
        internal void Pin(bool value)
        {
            pinned=value;if(handle==IntPtr.Zero)return;
            IntPtr owner=value?IntPtr.Zero:GetShellWindow();
            if(ReadStyle(handle,-8)!=owner)SetStyle(handle,-8,owner);
            SetWindowPos(handle,new IntPtr(value?-1:1),0,0,0,0,0x0213);
            Schedule();
            WidgetBlur.Sync(host);
        }
        void Schedule(){
            if(queued||handle==IntPtr.Zero)return;
            queued=true;host.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(delegate{queued=false;Round();}));
        }
        void Round(){
            Bounds r;
            if(handle==IntPtr.Zero||!GetWindowRect(handle,out r))return;
            if(PlatformSupport.IsWindows11){int n=2; DwmSetWindowAttribute(handle,33,ref n,4);}
            int d=(int)Math.Round(Math.Max(96,GetDpiForWindow(handle))/96d*28);
            var region=CreateRoundRectRgn(0,0,r.R-r.L+1,r.B-r.T+1,d,d);
            if(region!=IntPtr.Zero&&SetWindowRgn(handle,region,true)==0)DeleteObject(region);
            WidgetBlur.Sync(host);
        }
        IntPtr Hook(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
            if(msg==0x46&&!pinned&&lp!=IntPtr.Zero){
                var pos=(Placement)Marshal.PtrToStructure(lp,typeof(Placement));
                if((pos.Flags&4)==0){
                    pos.After=new IntPtr(1);pos.Flags|=0x210;
                    Marshal.StructureToPtr(pos,lp,false);
                }
            }
            if(msg==0x2e0||msg==0x7e||msg==0x31a||msg==0x31e||msg==0x232)Schedule();
            if(msg==0x21){handled=true;return new IntPtr(3);}
            return IntPtr.Zero;
        }
    }
}
