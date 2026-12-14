using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RelayService
{
    internal static class PreviousMonitor
    {
        delegate bool Visitor(IntPtr hwnd,IntPtr unused);
        [DllImport("user32.dll")]static extern bool EnumWindows(Visitor visit,IntPtr unused);
        [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder name,int max);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);

        // Migrate only the exact 2.6 bundled GUI in the current login. Let the
        // application's own exit handler dispose drivers and flush any open log.
        internal static bool CloseBundled(){
            try{
                var target=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"RelayMonitor\LibreHardwareMonitor-0.9.6\LibreHardwareMonitor.exe");
                if(!File.Exists(target))return true;
                using(var sha=SHA256.Create())
                using(var data=File.OpenRead(target))
                    if(BitConverter.ToString(sha.ComputeHash(data)).Replace("-","")!="FE216A48A48A6048156A133A39B960437D781A4C9214E5ABC0F26F666F61BA22")return true;
                int session=Process.GetCurrentProcess().SessionId;
                foreach(var p in Process.GetProcessesByName("LibreHardwareMonitor"))
                using(p){
                    if(p.SessionId!=session||!String.Equals(p.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))continue;
                    EnumWindows(delegate(IntPtr hwnd,IntPtr unused){
                        int pid;GetWindowThreadProcessId(hwnd,out pid);
                        if(pid==p.Id){
                            var title=new StringBuilder(256);GetWindowText(hwnd,title,256);
                            if(title.ToString().StartsWith("Libre Hardware Monitor",StringComparison.Ordinal))
                                PostMessage(hwnd,0x10,IntPtr.Zero,IntPtr.Zero);
                        }
                        return true;
                    },IntPtr.Zero);
                    if(!p.WaitForExit(4000))return false;
                }
                return true;
            }catch(Exception){return false;}
        }
    }
}
