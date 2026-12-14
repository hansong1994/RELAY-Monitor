using System;
using System.IO;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

[assembly:AssemblyTitle("RELAY 界标 · 安装或移除后台测温")]
[assembly:AssemblyProduct("RELAY Monitor")]
[assembly:AssemblyVersion("2.7.0.0")]

namespace RelayService
{
    internal static class KitSetup
    {
        const string Name="RelaySensors";
        static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"RELAY Sensors");
        static readonly string Worker=Path.Combine(Folder,"RelaySensors.exe");
        static readonly string[] Files={"RelaySensors.exe","LibreHardwareMonitorLib.dll","BlackSharp.Core.dll","DiskInfoToolkit.dll",
            "HidSharp.dll","RAMSPDToolkit-NDD.dll","System.Memory.dll","System.Runtime.CompilerServices.Unsafe.dll","System.Buffers.dll","System.Numerics.Vectors.dll"};
        [DllImport("advapi32",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr OpenSCManager(string machine,string db,uint access);
        [DllImport("advapi32",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr OpenService(IntPtr scm,string name,uint access);
        [DllImport("advapi32",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateService(IntPtr scm,string name,string display,uint access,uint type,uint start,uint error,string path,
                                            string group,IntPtr tag,string depends,string account,string password);
        [DllImport("advapi32",SetLastError=true)] static extern bool DeleteService(IntPtr service);
        [DllImport("advapi32")] static extern bool CloseServiceHandle(IntPtr service);
        [DllImport("advapi32",SetLastError=true)] static extern bool SetServiceObjectSecurity(IntPtr handle,int info,byte[] sd);
        [DllImport("advapi32",SetLastError=true)] static extern bool QueryServiceObjectSecurity(IntPtr handle,int info,byte[] sd,int length,out int needed);

        // Add START and QUERY_STATUS to this service only. SCM retains all other access rules.
        static void AllowStart(IntPtr service){
            int n;
            QueryServiceObjectSecurity(service,4,null,0,out n);
            if(n<=0||n>65536)throw new Win32Exception();
            byte[] sd=new byte[n];
            if(!QueryServiceObjectSecurity(service,4,sd,n,out n))throw new Win32Exception();
            var d=new CommonSecurityDescriptor(false,false,sd,0);
            d.DiscretionaryAcl.AddAccess(AccessControlType.Allow,new SecurityIdentifier(WellKnownSidType.InteractiveSid,null),
                                          0x14,InheritanceFlags.None,PropagationFlags.None);
            sd=new byte[d.BinaryLength];d.GetBinaryForm(sd,0);
            if(!SetServiceObjectSecurity(service,4,sd))throw new Win32Exception();
        }

        static void Copy(string file){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(file))
            using(var output=new FileStream(Path.Combine(Folder,file),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                stream.CopyTo(output);
        }
        static void Driver(){
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))
                if(key!=null)return;
            const string name="PawnIO_setup.exe";
            Copy(name);
            string exe=Path.Combine(Folder,name);
            try{
                using(var setup=Process.Start(new ProcessStartInfo(exe,"-install"){UseShellExecute=false,WorkingDirectory=Folder}))
                    setup.WaitForExit();
            }finally{try{File.Delete(exe);}catch(IOException){}}
        }
        static void Clean(){
            foreach(string f in Files)File.Delete(Path.Combine(Folder,f));
            File.Delete(Path.Combine(Folder,"PawnIO_setup.exe"));
            // Never recursively remove personal additions or unknown subdirectories.
            if(Directory.GetFileSystemEntries(Folder).Length==0)Directory.Delete(Folder);
        }
        static int Install(IntPtr scm){
            if(Directory.Exists(Folder)||File.Exists(Folder))return 21;
            var rights=new DirectorySecurity();
            rights.SetAccessRuleProtection(true,false);
            foreach(string sid in new[]{"S-1-5-18","S-1-5-32-544","S-1-5-32-545"})
                rights.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid),sid.EndsWith("-545")?
                    FileSystemRights.ReadAndExecute:FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,AccessControlType.Allow));
            Directory.CreateDirectory(Folder,rights);
            if((File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0)return 21;
            bool ok=false;
            try{
                foreach(string f in Files)Copy(f);
                IntPtr service=CreateService(scm,Name,"RELAY 界标 · 硬件测温",0x70000,0x10,3,1,"\""+Worker+"\"",null,IntPtr.Zero,null,null,null);
                if(service==IntPtr.Zero)throw new Win32Exception();
                try{
                    AllowStart(service);
                    Driver();
                    ok=true;
                }finally{if(!ok)DeleteService(service);CloseServiceHandle(service);}
            }finally{if(!ok)Clean();}
            bool migrated=PreviousMonitor.CloseBundled();
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))
                if(key==null)return 11;
            return migrated?0:12;
        }
        static int Remove(IntPtr scm){
            if(!Directory.Exists(Folder)||(File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0)return 21;
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Name)){
                if(key==null||!String.Equals(key.GetValue("ImagePath") as string,"\""+Worker+"\"",StringComparison.OrdinalIgnoreCase))return 21;
            }
            using(var ctl=new ServiceController(Name)){
                if(ctl.Status!=ServiceControllerStatus.Stopped){
                    if(ctl.Status!=ServiceControllerStatus.StopPending)ctl.Stop();
                    ctl.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(14));
                }
            }
            IntPtr service=OpenService(scm,Name,0x10000);
            if(service==IntPtr.Zero)throw new Win32Exception();
            try{if(!DeleteService(service))throw new Win32Exception();}
            finally{CloseServiceHandle(service);}
            for(int i=0;;++i)try{Clean();return 0;}catch(IOException){if(i>=8)throw;System.Threading.Thread.Sleep(250);}
        }

        static int Main(string[] args){
            if(args.Length!=1||(args[0]!="--install"&&args[0]!="--remove"))return 20;
            if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 24;
            try{
                if(!Path.IsPathRooted(Folder))return 21;
                Environment.CurrentDirectory=Environment.SystemDirectory;
                IntPtr scm=OpenSCManager(null,null,3);
                if(scm==IntPtr.Zero)throw new Win32Exception();
                try{return args[0]=="--install"?Install(scm):Remove(scm);}
                finally{CloseServiceHandle(scm);}
            }catch(Win32Exception x){return 1000+x.NativeErrorCode;}
            catch(UnauthorizedAccessException){return 24;}
            catch(IOException){return 25;}
            catch(Exception){return 26;}
        }
    }
}
