using System;
using System.IO;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;

namespace Relay
{
    internal static class SensorBundle
    {
        // Only explicit actions in the sensor page invoke this installer.
        internal static int Configure(bool remove){
            string dir=Path.Combine(Path.GetTempPath(),"Relay-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(dir,"RelaySensorSetup.exe");
            Directory.CreateDirectory(dir);
            try{
                using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("RelaySensorSetup.exe"))
                using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))source.CopyTo(f);
                using(var readLock=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var proc=Process.Start(new ProcessStartInfo(path,remove?"--remove":"--install"){
                    WorkingDirectory=Environment.SystemDirectory,UseShellExecute=true,Verb="runas"})){
                    proc.WaitForExit();
                    return proc.ExitCode;
                }
            }catch(Win32Exception ex){if(ex.NativeErrorCode==1223)return 1223;throw;}
            finally{try{File.Delete(path);Directory.Delete(dir);}catch{}}
        }
    }
}
