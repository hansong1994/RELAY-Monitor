using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Relay
{
    // Only open known battery-capable interfaces. Never open keyboard or pointer
    // collections for reading. No exclusive handles, drivers, or device configuration.
    internal static class PeripheralHid
    {
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out uint count, ref Guid guid, string instance, uint flags);
        [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string instance, [Out] char[] data, uint count, uint flags);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFileW(string path, uint access, int share, IntPtr sa, int disposition, int flags, IntPtr template);
        [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pp);
        [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)] static extern bool HidD_FreePreparsedData(IntPtr pp);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp, [Out] ushort[] caps);
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, [Out] byte[] caps, ref ushort count, IntPtr pp);
        [DllImport("hid.dll")] static extern int HidP_GetButtonCaps(int type, [Out] byte[] caps, ref ushort count, IntPtr pp);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, int count, out int n, IntPtr ov);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool WriteFile(SafeFileHandle h, IntPtr b, int count, out int n, IntPtr ov);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out int n, bool wait);

        internal static IEnumerable<string> Paths()
        {
            Guid g;
            HidD_GetHidGuid(out g);
            for (int i=0;i<2;i++)
            {
                uint n;
                if(CM_Get_Device_Interface_List_SizeW(out n,ref g,null,0)!=0 || n<2 || n>1048576) break;
                var chars=new char[n];
                if(CM_Get_Device_Interface_ListW(ref g,null,chars,n,0)==0)
                    return new string(chars).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
            }
            return new string[0];
        }

        internal static SafeFileHandle Open(string path,uint access)
        {
            return CreateFileW(path,access,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
        }

        // HIDP_CAPS and the fixed Windows HIDP_{BUTTON,VALUE}_CAPS descriptors.
        internal static ushort[] Inspect(SafeFileHandle h, Action<int,bool,byte[],int> field)
        {
            var caps = new ushort[32];
            IntPtr pp;
            if(h.IsInvalid || !HidD_GetPreparsedData(h,out pp)) return caps;
            try
            {
                if(HidP_GetCaps(pp,caps)<0 || field==null) return caps;
                for(int type=0;type<3;type++) for(int kind=0;kind<2;kind++)
                {
                    ushort count=caps[23+type*3+kind];
                    if(count==0 || count>1024)continue;
                    var buffer=new byte[72*count];
                    int status=kind==0 ? HidP_GetButtonCaps(type,buffer,ref count,pp)
                                       : HidP_GetValueCaps(type,buffer,ref count,pp);
                    if(status<0)continue;
                    for(int j=0;j<count && j*72<buffer.Length;j++)field(type,kind==0,buffer,j*72);
                }
                return caps;
            }
            finally { HidD_FreePreparsedData(pp); }
        }

        // Limit a receiver request to one short transaction. Keep the native
        // buffer alive until its own overlapped I/O is completed or cancelled.
        static bool Transfer(SafeFileHandle h, byte[] report, bool send, int ms)
        {
            using(var done=new ManualResetEvent(false))
            {
                IntPtr b=Marshal.AllocHGlobal(report.Length+32);
                try
                {
                    IntPtr ov=IntPtr.Add(b,report.Length);
                    for(int i=0;i<24;i+=8)Marshal.WriteInt64(ov,i,0);
                    Marshal.WriteIntPtr(ov,24,done.SafeWaitHandle.DangerousGetHandle());
                    if(send) Marshal.Copy(report,0,b,report.Length);
                    int n;
                    bool ok=send?WriteFile(h,b,report.Length,out n,ov):ReadFile(h,b,report.Length,out n,ov);
                    if(!ok)
                    {
                        if(Marshal.GetLastWin32Error()!=997)return false;
                        if(!done.WaitOne(ms))
                        {
                            CancelIoEx(h,ov);
                            GetOverlappedResult(h,ov,out n,true);
                            return false;
                        }
                        if(!GetOverlappedResult(h,ov,out n,false))return false;
                    }
                    if(n!=report.Length)return false;
                    if(!send)Marshal.Copy(b,report,0,n);
                    return true;
                }
                finally {Marshal.FreeHGlobal(b);}
            }
        }

        // The two status queries are the only output reports this reader sends.
        // The caller checks VID/PID, interface, collection, page and report IDs.
        internal static byte[] Query(SafeFileHandle h, byte id, byte property)
        {
            if(!((id==0xcc && (property==7||property==8)) || (id==3 && property==7)))return null;
            var b=new byte[64];
            b[0]=id; b[1]=0x12; b[2]=property;
            if(!Transfer(h,b,true,250))return null;
            var clock=Stopwatch.StartNew();
            for(int i=0;i<5;i++)
            {
                int left=360-(int)clock.ElapsedMilliseconds;
                if(left<=0||!Transfer(h,b,false,left))break;
                if(b[0]!=id || b[1]!=0x12 || b[2]!=property)continue;
                if(b[5]==0xff && b[6]==0xaa)return null;
                return b;
            }
            return null;
        }
    }
}
