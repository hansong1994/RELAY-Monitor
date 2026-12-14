using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Relay
{
    internal sealed class SensorClient : IDisposable
    {
        const string ServiceName="RelaySensors";
        const string Channel="RelaySensors.v1";
        [StructLayout(LayoutKind.Sequential)]
        struct Status {public uint Type,State,Accept,ExitCode,ServiceCode,Checkpoint,WaitHint,Pid,Flags;}
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]static extern IntPtr OpenSCManager(string machine,string db,int access);
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]static extern IntPtr OpenService(IntPtr manager,string name,int access);
        [DllImport("advapi32.dll")]static extern bool QueryServiceStatusEx(IntPtr service,int level,out Status status,int size,out int needed);
        [DllImport("advapi32.dll")]static extern bool CloseServiceHandle(IntPtr handle);
        [DllImport("kernel32.dll")]static extern bool GetNamedPipeServerProcessId(SafePipeHandle h,out uint pid);

        static uint ProcessId(){
            var scm=OpenSCManager(null,null,1);
            if(scm==IntPtr.Zero)return 0;
            try{
                var svc=OpenService(scm,ServiceName,4);
                if(svc==IntPtr.Zero)return 0;
                try{
                    int needed;
                    Status s;
                    return QueryServiceStatusEx(svc,0,out s,Marshal.SizeOf(typeof(Status)),out needed)&&s.State==4?s.Pid:0;
                }finally{CloseServiceHandle(svc);}
            }finally{CloseServiceHandle(scm);}
        }
        internal static bool Installed{
            get{try{using(var ctl=new ServiceController(ServiceName)){return (int)ctl.Status>0;}}catch{return false;}}
        }
        readonly object gate=new object();
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly Stopwatch time=Stopwatch.StartNew();
        long latest;
        SensorLog sample;
        volatile bool enabled,disposed;
        NamedPipeClientStream active;
        Thread thread;
        internal SensorLog Current{
            get{lock(gate)return enabled && time.ElapsedMilliseconds-latest<6500?sample:null;}
        }
        internal void Enable(bool value){
            NamedPipeClientStream close=null;
            lock(gate){
                if(disposed)return;
                enabled=value;
                if(!enabled){close=active;sample=null;}
                if(thread==null&&value){
                    thread=new Thread(Loop){IsBackground=true,Name="RELAY sensor channel"};
                    thread.Start();
                }
                wake.Set();
            }
            if(close!=null)try{close.Dispose();}catch{}
        }
        internal static SensorLog Decode(string text){
            var result=new SensorLog{Provider="RELAY · 服务",Status="传感器未提供 CPU 温度"};
            foreach(string line in text.Split('\n')){
                if(line.Length==0 || line.Length>256)continue;
                var fields=line.TrimEnd('\r').Split('\t');
                if(fields.Length!=3)continue;
                string[] id=fields[0].Trim('/').Split('/');
                if(id.Length!=4)continue;
                double value;
                if(!double.TryParse(fields[2],NumberStyles.Float,CultureInfo.InvariantCulture,out value))value=double.NaN;
                result.Consider(id[0],id[1],id[2],fields[1],value);
            }
            return result;
        }
        static byte[] Receive(NamedPipeClientStream pipe,int size){
            var data=new byte[size];int offset=0;
            while(offset<size){
                var read=pipe.ReadAsync(data,offset,size-offset);
                if(!read.Wait(10000)||read.Result==0)throw new EndOfStreamException();
                offset+=read.Result;
            }
            return data;
        }
        void Connect(){
            using(var ctl=new ServiceController(ServiceName)){
                if(ctl.Status==ServiceControllerStatus.Stopped&&enabled&&!disposed)ctl.Start();
                ctl.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(5));
            }
            using(var pipe=new NamedPipeClientStream(".",Channel,PipeDirection.In,PipeOptions.Asynchronous,TokenImpersonationLevel.Anonymous)){
                lock(gate){if(disposed||!enabled)return;active=pipe;}
                try{
                    pipe.Connect(2500);
                    uint pid;
                    if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid)||pid==0||pid!=ProcessId())return;
                    while(enabled&&!disposed){
                        int count=BitConverter.ToInt32(Receive(pipe,4),0);
                        if(count<0||count>65536)break;
                        if(count==0)continue;
                        var payload=Decode(Encoding.UTF8.GetString(Receive(pipe,count)));
                        lock(gate){if(enabled&&!disposed&&active==pipe){latest=time.ElapsedMilliseconds;sample=payload;}}
                    }
                }finally{lock(gate){active=null;sample=null;}}
            }
        }
        void Loop(){
            int backoff=500;
            try{
                while(!disposed){
                    if(!enabled){wake.WaitOne();backoff=500;continue;}
                    if(!Installed){wake.WaitOne(30000);continue;}
                    long began=time.ElapsedMilliseconds;
                    try{Connect();}catch(Exception e){Trace.WriteLine(e.Message);}
                    if(disposed)break;
                    backoff=time.ElapsedMilliseconds-began>8000?500:Math.Min(15000,backoff*2);
                    wake.WaitOne(backoff);
                }
            }finally{wake.Dispose();}
        }
        public void Dispose(){
            NamedPipeClientStream close;
            lock(gate){
                if(disposed)return;
                disposed=true;enabled=false;sample=null;close=active;
                if(thread==null)wake.Dispose();else wake.Set();
            }
            if(close!=null)try{close.Dispose();}catch{}
        }
    }
}
