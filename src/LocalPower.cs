using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Relay {
    internal enum PowerChoice { Sleep, Shutdown, Restart }

    // Called only from the interactive terminal. No service, shell or
    // command-line entry point is involved in a power transition.
    internal static class LocalPower {
        const uint TokenAdjustPrivileges=0x20, TokenQuery=8, PrivilegeEnabled=2;
        const uint PowerOff=8, Reboot=2, Planned=0x80000000;
        [StructLayout(LayoutKind.Sequential)]
        struct Privilege {
            internal uint Count, Low;
            internal int High;
            internal uint Attributes;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Luid {internal uint Low;internal int High;}

        // SYSTEM_POWER_CAPABILITIES in the Windows 11 SDK. Each BOOLEAN is
        // one byte. S0 low-power idle (Modern Standby) replaces S3 on many PCs.
        [StructLayout(LayoutKind.Explicit,Size=76)]
        struct Capabilities {
            [FieldOffset(3)] internal byte S1;
            [FieldOffset(4)] internal byte S2;
            [FieldOffset(5)] internal byte S3;
            [FieldOffset(20)] internal byte AoAc;
        }
        [DllImport("powrprof.dll",SetLastError=true)]
        static extern byte GetPwrCapabilities(out Capabilities capabilities);
        [DllImport("powrprof.dll",SetLastError=true)]
        static extern byte SetSuspendState(byte hibernate,byte force,byte disableWakeEvents);
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool ExitWindowsEx(uint flags,uint reason);
        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();
        [DllImport("advapi32.dll",SetLastError=true)]
        static extern bool OpenProcessToken(IntPtr process,uint access,out SafeAccessTokenHandle token);
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool LookupPrivilegeValue(string machine,string name,out Luid value);
        [DllImport("advapi32.dll",SetLastError=true)]
        static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token,bool all,ref Privilege state,
            int length,out Privilege previous,out int used);
        [DllImport("advapi32.dll",EntryPoint="AdjustTokenPrivileges",SetLastError=true)]
        static extern bool RestorePrivilege(SafeAccessTokenHandle token,bool all,ref Privilege state,
            int length,IntPtr previous,IntPtr used);

        internal static bool CanSleep(){
            Capabilities caps;
            return GetPwrCapabilities(out caps)!=0&&(caps.S1!=0||caps.S2!=0||caps.S3!=0||caps.AoAc!=0);
        }
        internal static void Request(PowerChoice choice){
            if(choice!=PowerChoice.Sleep&&choice!=PowerChoice.Restart&&choice!=PowerChoice.Shutdown)
                throw new ArgumentOutOfRangeException("choice");
            if(choice==PowerChoice.Sleep&&!CanSleep())throw new NotSupportedException();
            Luid id;
            if(!LookupPrivilegeValue(null,"SeShutdownPrivilege",out id))throw new Win32Exception();
            SafeAccessTokenHandle token;
            if(!OpenProcessToken(GetCurrentProcess(),TokenAdjustPrivileges|TokenQuery,out token))
                throw new Win32Exception();
            using(token){
                var state=new Privilege{Count=1,Low=id.Low,High=id.High,Attributes=PrivilegeEnabled};
                Privilege previous;int used;
                bool enabled=AdjustTokenPrivileges(token,false,ref state,Marshal.SizeOf(state),out previous,out used);
                int error=Marshal.GetLastWin32Error();
                // AdjustTokenPrivileges can return true with ERROR_NOT_ALL_ASSIGNED.
                if(!enabled||error!=0)throw new Win32Exception(error);
                try{
                    // Never force applications closed. Let Windows handle save
                    // prompts and preserve wake events when selecting sleep.
                    bool ok=choice==PowerChoice.Sleep ? SetSuspendState(0,0,0)!=0 :
                        ExitWindowsEx(choice==PowerChoice.Restart?Reboot:PowerOff,Planned);
                    if(!ok)throw new Win32Exception();
                }finally{
                    if(previous.Count!=0)
                        RestorePrivilege(token,false,ref previous,0,IntPtr.Zero,IntPtr.Zero);
                }
            }
        }
    }
}
