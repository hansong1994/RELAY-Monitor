using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Relay {
    internal enum AccountChoice { Lock, SwitchUser, SignOut }

    // Only the interactive caller's current session. No user/session IDs,
    // account enumeration or credentials are accepted from the UI.
    internal static class LocalAccount {
        const uint CurrentSession=0xffffffff, Logoff=0, Planned=0x80000000;

        [DllImport("user32.dll", SetLastError=true)]
        static extern bool LockWorkStation();
        [DllImport("user32.dll", SetLastError=true)]
        static extern bool ExitWindowsEx(uint flags,uint reason);
        [DllImport("wtsapi32.dll", SetLastError=true)]
        static extern bool WTSDisconnectSession(IntPtr server,uint session,bool wait);

        internal static bool IsRemote {get{return System.Windows.Forms.SystemInformation.TerminalServerSession;}}

        internal static bool SwitchAllowed(){
            try{
                object hidden=Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System",
                    "HideFastUserSwitching",0);
                return !(hidden is int)||(int)hidden==0;
            }catch(UnauthorizedAccessException){return false;}
            catch(System.Security.SecurityException){return false;}
            catch(System.IO.IOException){return false;}
        }

        internal static void Request(AccountChoice choice){
            bool started;
            switch(choice){
                case AccountChoice.Lock:
                    started=LockWorkStation();break;
                case AccountChoice.SwitchUser:
                    if(!SwitchAllowed())throw new UnauthorizedAccessException();
                    // Some console hosts do not support session disconnect.
                    // In that case the Windows lock screen also offers account
                    // selection. Never lock the physical console for an RDP user.
                    bool remote=IsRemote;
                    started=WTSDisconnectSession(IntPtr.Zero,CurrentSession,true);
                    if(!started&&!remote)started=LockWorkStation();
                    break;
                case AccountChoice.SignOut:
                    // Allow Windows and other applications to prompt for unsaved work.
                    started=ExitWindowsEx(Logoff,Planned);break;
                default:throw new ArgumentOutOfRangeException("choice");
            }
            if(!started)throw new Win32Exception();
        }
    }
}
