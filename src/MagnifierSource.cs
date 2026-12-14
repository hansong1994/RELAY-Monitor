using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Relay
{
    // Private, hidden Magnifier control. Create, use and dispose on the same
    // dedicated thread. Coordinates are absolute physical desktop pixels.
    internal sealed class MagnifierSource : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public uint Width, Height; public Guid Format;
            public uint Stride, Offset; public UIntPtr Size;
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate bool ImageCallback(IntPtr control, IntPtr src, Header input, IntPtr dst,
            Header output, Bounds unclipped, Bounds clipped, IntPtr dirty);
        private sealed class Slot
        {
            internal IntPtr Hwnd;
            internal int Width, Height;
            internal long Used;
            internal ImageCallback Callback;
        }
        private static readonly Guid Format = new Guid("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9");
        private static readonly Guid Bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f");
        private readonly int thread = Thread.CurrentThread.ManagedThreadId;
        // Four independent surfaces can each straddle two displays. Empty
        // slots cost only a reference. Native controls are created on demand.
        private Slot[] controls = new Slot[8];
        private bool initialized, valid;
        private long stamp;
        private IntPtr host;
        private IntPtr[] filters;
        private byte[] destination;
        private Slot reading;
        readonly uint current;
        internal MagnifierSource(IntPtr[] excluded,uint ownerProcess)
        {
            current=ownerProcess;
            try
            {
                Check(MagInitialize(), "MagInitialize");
                initialized = true;
                host = CreateWindowEx(0x00080000, "Static", "", 0, 0,0,0,0,
                    IntPtr.Zero,IntPtr.Zero,GetModuleHandle(null),IntPtr.Zero);
                Check(host != IntPtr.Zero, "Host");
                Filter(excluded);
            }
            catch { Dispose(); throw; }
        }
        private void VerifyThread()
        {
            if (Thread.CurrentThread.ManagedThreadId != thread) throw new InvalidOperationException("Wrong sampler thread.");
        }
        private static void Check(bool ok, string method)
        {
            if(!ok) throw new Win32Exception(Marshal.GetLastWin32Error(),method);
        }
        internal void Filter(IntPtr[] excluded)
        {
            VerifyThread();
            if (host == IntPtr.Zero) throw new ObjectDisposedException("MagnifierSource");
            if (excluded == null) throw new ArgumentNullException("excluded");
            bool same = filters != null && filters.Length == excluded.Length;
            for (int i=0; i<excluded.Length; i++)
            {
                uint process;
                if (excluded[i]==IntPtr.Zero || GetWindowThreadProcessId(excluded[i],out process)==0 || process!=current)
                    throw new ArgumentException("Expected a window belonging to RELAY.");
                if (same && filters[i]!=excluded[i]) same=false;
            }
            if (same) return;
            // A filter change on an existing control can leave old cached pixels.
            Reset();
            filters = (IntPtr[])excluded.Clone();
        }
        internal void RetainSizes(Int32Rect[] active)
        {
            VerifyThread();
            int kept=0;
            for (int i=0;i<controls.Length;i++)
            {
                Slot slot=controls[i];
                if (slot==null) continue;
                bool needed=false;
                foreach (var r in active)
                    if (slot.Width==r.Width && slot.Height==r.Height) { needed=true; break; }
                if (needed) controls[kept++]=slot;
                else Drop(slot);
            }
            // Find stops at the first free slot, so keep the array compact.
            Array.Clear(controls,kept,controls.Length-kept);
            if (active.Length>controls.Length) Array.Resize(ref controls,active.Length);
        }
        private Slot Find(int width, int height)
        {
            int replace = 0;
            for (int i=0; i<controls.Length; i++)
            {
                var existing=controls[i];
                if (existing==null){replace=i;break;}
                if (existing.Width==width && existing.Height==height)return existing;
                if (existing.Used<controls[replace].Used) replace=i;
            }
            Drop(controls[replace]);
            controls[replace]=null;
            // Never resize a live Magnifier control. Changing WM_SIZE can
            // trigger a native draw with stale dimensions before the new crop.
            var slot=new Slot { Width=width,Height=height };
            try
            {
                slot.Hwnd=CreateWindowEx(0,"Magnifier","",0x50000000,0,0,width,height,
                    host,IntPtr.Zero,GetModuleHandle(null),IntPtr.Zero);
                Check(slot.Hwnd!=IntPtr.Zero,"Magnifier");
                if(filters.Length!=0)
                    Check(MagSetWindowFilterList(slot.Hwnd,0,filters.Length,filters),"MagSetWindowFilterList");
                // Some versions supply an internal value, not the child HWND,
                // in the first argument. Route calls by the registered delegate.
                slot.Callback=delegate(IntPtr unused,IntPtr src,Header input,IntPtr dst,Header output,
                    Bounds unclipped,Bounds clipped,IntPtr dirty)
                {
                    return Receive(slot,src,input);
                };
                Check(MagSetImageScalingCallback(slot.Hwnd,slot.Callback),"MagSetImageScalingCallback");
                controls[replace]=slot;
                return slot;
            }
            catch {Drop(slot);throw;}
        }
        internal bool TryRead(Int32Rect region,byte[] pixels)
        {
            VerifyThread();
            if (host==IntPtr.Zero) throw new ObjectDisposedException("MagnifierSource");
            if (region.Width<=0 || region.Height<=0 || region.Width>16384 || region.Height>16384 ||
                pixels==null || (long)region.Width*region.Height*4>pixels.Length)
                throw new ArgumentException("Invalid crop.");
            var bounds=new Bounds{L=region.X,T=region.Y,R=checked(region.X+region.Width),B=checked(region.Y+region.Height)};
            var slot=Find(region.Width,region.Height);
            slot.Used=++stamp;
            destination=pixels;
            reading=slot;
            valid=false;
            try
            {
                Check(MagSetWindowSource(slot.Hwnd,bounds),"MagSetWindowSource");
                return valid;
            }
            finally { reading=null; destination=null; }
        }
        private bool Receive(Slot slot,IntPtr src,Header h)
        {
            try
            {
                if (thread!=Thread.CurrentThread.ManagedThreadId || reading!=slot || destination==null)return true;
                int stride=slot.Width*4;
                if (src==IntPtr.Zero || (h.Format!=Format && h.Format!=Bgra) ||
                    h.Width!=slot.Width || h.Height!=slot.Height || h.Stride<stride)return true;
                // Some DWM builds report a residual offset even on an exactly
                // sized, tightly packed callback. Never read past cbSize.
                ulong required=(ulong)h.Stride*(h.Height-1)+(uint)stride;
                ulong size=h.Size.ToUInt64();
                if(required>size)return true;
                uint offset=h.Offset;
                if(offset>size-required){
                    if(h.Stride!=stride||required!=size)return true;
                    offset=0;
                }
                if (h.Stride==stride)
                    Marshal.Copy(IntPtr.Add(src,checked((int)offset)),destination,0,stride*slot.Height);
                else for (int y=0;y<slot.Height;y++)
                    Marshal.Copy(IntPtr.Add(src,checked((int)(offset+y*h.Stride))),destination,y*stride,stride);
                // Windows reports 32bppRGBA for a little-endian BGRA bitmap.
                int n=stride*slot.Height;
                int p=0;
                while (p<n && destination[p]==0)p++;
                if (p==n)return true;
                for(int i=3;i<n;i+=4)destination[i]=255;
                valid=true;
            }
            catch(Exception){valid=false;}
            return true;
        }
        private static void Drop(Slot slot)
        {
            if (slot==null || slot.Hwnd==IntPtr.Zero)return;
            MagSetImageScalingCallback(slot.Hwnd,null);
            DestroyWindow(slot.Hwnd);
            slot.Hwnd=IntPtr.Zero;
            GC.KeepAlive(slot.Callback);
        }
        private void Reset()
        {
            for (int i=0;i<controls.Length;i++){Drop(controls[i]);controls[i]=null;}
        }
        public void Dispose()
        {
            VerifyThread();
            reading=null;
            destination=null;
            Reset();
            if(host!=IntPtr.Zero){ DestroyWindow(host); host=IntPtr.Zero; }
            if(initialized){ MagUninitialize(); initialized=false; }
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll",SetLastError=true)] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateWindowEx(uint ex,
            string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr obj);

        [DllImport("user32.dll",SetLastError=true)] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("Magnification.dll",SetLastError=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool MagInitialize();
        [DllImport("Magnification.dll",SetLastError=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool MagUninitialize();
        [DllImport("Magnification.dll",SetLastError=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool MagSetImageScalingCallback(IntPtr control, ImageCallback callback);
        [DllImport("Magnification.dll",SetLastError=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool MagSetWindowFilterList(IntPtr control,uint mode,int count,IntPtr[] list);
        [DllImport("Magnification.dll",SetLastError=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool MagSetWindowSource(IntPtr control,Bounds source);
    }
}





