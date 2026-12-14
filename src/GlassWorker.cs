using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Relay
{
    // A failure inside the native image callback must never bring down the
    // widget or the tray. Use an isolated instance with inherited anonymous
    // pipes only. No saved images, shared files, listening endpoint or tray.
    internal sealed class GlassWorker : IDisposable
    {
        internal const string Switch="--glass-sampler";
        const int SetLayout=-3, SetList=-2, Finish=-1;
        readonly Process child;
        readonly BinaryWriter input;
        readonly Stream output;
        readonly Timer timeout;
        long started;
        bool disposed;

        internal GlassWorker(){
            child=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,Switch){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true
            });
            try{
                input=new BinaryWriter(child.StandardInput.BaseStream);
                output=child.StandardOutput.BaseStream;
                timeout=new Timer(Watch,null,1000,1000);
                using(var own=Process.GetCurrentProcess())input.Write(own.Id);
            }catch{Dispose();throw;}
        }
        void Watch(object unused){
            long t=Interlocked.Read(ref started);
            if(t==0||Stopwatch.GetTimestamp()-t<Stopwatch.Frequency*6)return;
            try{if(!child.HasExited)child.Kill();}catch{}
        }
        internal void Filter(IntPtr[] windows){
            Interlocked.Exchange(ref started,Stopwatch.GetTimestamp());
            input.Write(SetList);
            input.Write(windows.Length);
            foreach(IntPtr h in windows)input.Write(h.ToInt64());
            input.Flush();
            if(output.ReadByte()!=1)throw new IOException("Glass control unavailable.");
            Interlocked.Exchange(ref started,0);
        }
        // Only dimensions cross the pipe here. Moving a window without
        // changing its crop sizes needs no cache reconfiguration.
        internal void Layout(Int32Rect[] areas){
            Interlocked.Exchange(ref started,Stopwatch.GetTimestamp());
            input.Write(SetLayout);
            input.Write(areas.Length);
            foreach(var r in areas){input.Write(r.Width);input.Write(r.Height);}
            input.Flush();
            if(output.ReadByte()!=1)throw new IOException("Glass layout unavailable.");
            Interlocked.Exchange(ref started,0);
        }
        internal int Read(int slot,Int32Rect rect,byte[] pixels,bool force){
            Interlocked.Exchange(ref started,Stopwatch.GetTimestamp());
            input.Write(slot);input.Write(force);
            input.Write(rect.X);input.Write(rect.Y);input.Write(rect.Width);input.Write(rect.Height);
            input.Flush();
            int result=output.ReadByte();
            if(result==1){
                int offset=0;
                while(offset<pixels.Length){
                    int n=output.Read(pixels,offset,pixels.Length-offset);
                    if(n<=0)throw new EndOfStreamException();
                    offset+=n;
                }
            }else if(result!=0&&result!=2)throw new IOException("Glass sampling stopped.");
            Interlocked.Exchange(ref started,0);
            return result;
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;
            if(timeout!=null)timeout.Dispose();
            try{if(input!=null){input.Write(Finish);input.Flush();}}catch{}
            try{if(input!=null)input.Dispose();}catch{}
            try{if(output!=null)output.Dispose();}catch{}
            try{if(!child.WaitForExit(1200)){child.Kill();child.WaitForExit(500);}}catch{}
            child.Dispose();
        }

        [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)]
        static extern int memcmp(byte[] a,byte[] b,UIntPtr bytes);

        // Child entry point. The parent sends only active visible glass areas.
        // Keep previous pixels here so static regions never cross the pipe twice.
        internal static int Serve(){
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected)return 2;
            try{
                using(var reader=new BinaryReader(Console.OpenStandardInput()))
                using(var writer=Console.OpenStandardOutput())
                using(var parent=Process.GetProcessById(reader.ReadInt32())){
                    if(!string.Equals(parent.MainModule.FileName,Assembly.GetExecutingAssembly().Location,
                        StringComparison.OrdinalIgnoreCase))return 3;
                    parent.Exited+=delegate{Environment.Exit(0);};
                    parent.EnableRaisingEvents=true;
                    using(var source=new MagnifierSource(new IntPtr[0],(uint)parent.Id)){
                        var history=new byte[32][];
                        byte[] buffer=null;
                        bool configured=false;
                        while(!parent.HasExited){
                            int index=reader.ReadInt32();
                            if(index==Finish)return 0;
                            if(index==SetList){
                                int n=reader.ReadInt32();
                                if(n<1||n>8)return 4;
                                var windows=new IntPtr[n];
                                for(int i=0;i<n;i++)windows[i]=new IntPtr(reader.ReadInt64());
                                source.Filter(windows);
                                Array.Clear(history,0,history.Length);
                                configured=true;
                                writer.WriteByte(1);writer.Flush();
                                continue;
                            }
                            if(index==SetLayout){
                                int n=reader.ReadInt32(), largest=0;
                                if(n<1||n>history.Length||!configured)return 4;
                                var sizes=new Int32Rect[n];
                                for(int i=0;i<n;i++){
                                    int w=reader.ReadInt32(),h=reader.ReadInt32();
                                    if(w<1||h<1||w>16384||h>16384||(long)w*h>12000000)return 6;
                                    sizes[i]=new Int32Rect(0,0,w,h);
                                    int sizeBytes=w*h*4;
                                    largest=Math.Max(largest,sizeBytes);
                                    if(history[i]!=null&&history[i].Length!=sizeBytes)history[i]=null;
                                }
                                Array.Clear(history,n,history.Length-n);
                                if(buffer!=null&&buffer.Length>largest*2)buffer=null;
                                source.RetainSizes(sizes);
                                writer.WriteByte(1);writer.Flush();
                                continue;
                            }
                            if(index<0||index>=history.Length||!configured)return 5;
                            bool force=reader.ReadBoolean();
                            var area=new Int32Rect(reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32());
                            if(area.Width<=0||area.Height<=0||(long)area.Width*area.Height>12000000)return 6;
                            int bytes=area.Width*area.Height*4;
                            if(buffer==null||buffer.Length<bytes)buffer=new byte[bytes];
                            bool ok=false;
                            try{
                                for(int repeat=0;repeat<3&&!ok;repeat++)ok=source.TryRead(area,buffer);
                            }catch(System.ComponentModel.Win32Exception){ok=false;}
                            catch(ArgumentException){ok=false;}
                            if(!ok){
                                history[index]=null;
                                writer.WriteByte(2);writer.Flush();
                                continue;
                            }
                            byte[] old=history[index];
                            bool changed=force||old==null||old.Length!=bytes||memcmp(old,buffer,(UIntPtr)(uint)bytes)!=0;
                            writer.WriteByte(changed?(byte)1:(byte)0);
                            if(changed){
                                if(old==null||old.Length!=bytes)old=history[index]=new byte[bytes];
                                Buffer.BlockCopy(buffer,0,old,0,bytes);
                                writer.Write(buffer,0,bytes);
                            }
                            writer.Flush();
                        }
                    }
                }
            }catch(EndOfStreamException){return 0;}
            catch(Exception){return 8;}
            return 0;
        }
    }
}
