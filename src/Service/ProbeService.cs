using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace RelayService
{
    internal sealed class ProbeService : ServiceBase
    {
        ProbeHost host;
        Thread worker;
        volatile bool stopping;

        static void Main()
        {
            using (var service = new ProbeService()) ServiceBase.Run(service);
        }

        ProbeService()
        {
            ServiceName = "RelaySensors";
            AutoLog = false;
            CanStop = CanShutdown = true;
        }

        protected override void OnStart(string[] args)
        {
            using (var identity = WindowsIdentity.GetCurrent())
                if (!identity.IsSystem) throw new UnauthorizedAccessException();
            stopping = false;
            // Reserve the name before reporting SERVICE_RUNNING to the client.
            host = new ProbeHost();
            worker = new Thread(RunHost) { IsBackground = true };
            worker.Start();
        }

        void RunHost()
        {
            try { host.Run(); }
            catch (Exception) { ExitCode = 1; }
            if (!stopping) ThreadPool.QueueUserWorkItem(delegate {
                try { if (!stopping) Stop(); } catch (InvalidOperationException) { }
            });
        }

        protected override void OnStop()
        {
            stopping = true;
            if (host != null) host.RequestStop();
            if (worker != null && worker.IsAlive) worker.Join(3000);
        }
        protected override void OnShutdown() { OnStop(); }
    }

    // One asynchronous outbound pipe per reader. The server never reads a
    // client byte, accepts a path, or executes work on a client's behalf.
    internal sealed class ProbeHost
    {
        const string PipeName = @"\\.\pipe\RelaySensors.v1";
        const int MaxReaders = 16, MaxBytes = 65536;
        const uint Outbound = 2, Overlapped = 0x40000000, FirstInstance = 0x80000, RejectRemote = 8;

        [StructLayout(LayoutKind.Sequential)]
        struct Attributes { public int Length; public IntPtr Descriptor; public int Inherit; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafePipeHandle CreateNamedPipe(string name, uint access, uint mode, int instances,
            int outputBytes, int inputBytes, int timeout, ref Attributes security);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CancelIoEx(SafePipeHandle handle, IntPtr operation);

        static byte[] Security()
        {
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl, AccessControlType.Allow));
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
                PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
            return acl.GetSecurityDescriptorBinaryForm();
        }

        readonly byte[] descriptor = Security();
        NamedPipeServerStream Listen(bool first)
        {
            GCHandle pinned = GCHandle.Alloc(descriptor, GCHandleType.Pinned);
            try
            {
                var attributes = new Attributes { Length = Marshal.SizeOf(typeof(Attributes)),
                    Descriptor = pinned.AddrOfPinnedObject() };
                SafePipeHandle handle = CreateNamedPipe(PipeName, Outbound | Overlapped | (first ? FirstInstance : 0),
                    RejectRemote, MaxReaders + 1, 1024, 0, 1000, ref attributes);
                if (handle.IsInvalid)
                {
                    int error = Marshal.GetLastWin32Error();
                    handle.Dispose();
                    throw new Win32Exception(error);
                }
                try { return new NamedPipeServerStream(PipeDirection.Out, true, false, handle); }
                catch { handle.Dispose(); throw; }
            }
            finally { pinned.Free(); }
        }

        static void Close(NamedPipeServerStream pipe, Task pending)
        {
            if (pipe == null) return;
            try
            {
                if (pending != null)
                {
                    if (!pending.IsCompleted) CancelIoEx(pipe.SafePipeHandle, IntPtr.Zero);
                    pending.ContinueWith(t => { var ignored = t.Exception; },
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                }
            }
            finally { pipe.Dispose(); }
        }

        sealed class Reader
        {
            internal NamedPipeServerStream Pipe;
            internal Task Write;
            internal long Started;

            internal bool Send(byte[] packet, long now)
            {
                if (Write != null)
                {
                    if (!Write.IsCompleted) return now - Started < 1500;
                    if (Write.Status != TaskStatus.RanToCompletion) return false;
                    Write = null;
                }
                if (packet == null) return true;
                try
                {
                    Started = now;
                    Write = Pipe.WriteAsync(packet, 0, packet.Length);
                    return true;
                }
                catch (IOException) { return false; }
                catch (InvalidOperationException) { return false; }
            }
        }

        static byte[] Frame(string sample)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(sample);
            if (bytes.Length > MaxBytes) return new byte[4];
            // Compose once, then submit a single overlapped write to each
            // reader. Never call WaitForPipeDrain on an untrusted reader.
            using (var buffer = new MemoryStream(bytes.Length + 4))
            using (var writer = new BinaryWriter(buffer, Encoding.UTF8))
            {
                writer.Write(bytes.Length);
                writer.Write(bytes);
                writer.Flush();
                return buffer.ToArray();
            }
        }

        readonly ManualResetEvent quit = new ManualResetEvent(false);
        readonly List<Reader> clients = new List<Reader>();
        NamedPipeServerStream listener;
        Task accepting;
        Thread sampler;
        byte[] latest;
        volatile bool failed;

        internal ProbeHost() { listener = Listen(true); }
        internal void RequestStop() { try { quit.Set(); } catch (ObjectDisposedException) { } }

        void SampleLoop()
        {
            try
            {
                using (var probe = new HardwareProbe())
                {
                    var clock = Stopwatch.StartNew();
                    long due = 0;
                    while (!quit.WaitOne(0))
                    {
                        Interlocked.Exchange(ref latest, Frame(probe.Sample()));
                        due = Math.Max(due + 1000, clock.ElapsedMilliseconds + 10);
                        if (quit.WaitOne((int)Math.Max(0L, due - clock.ElapsedMilliseconds))) break;
                    }
                }
            }
            catch (Exception) { failed = true; }
        }

        // The dispatcher never waits on hardware or on an individual reader.
        // The first connected client starts the single shared sampler.
        internal void Run()
        {
            var clock = Stopwatch.StartNew();
            long emptySince = 0, lastFrame = 0, lastObservation = 0;
            try
            {
                while (!quit.WaitOne(0) && !failed)
                {
                    long now = clock.ElapsedMilliseconds;
                    if (accepting == null)
                    {
                        try { accepting = listener.WaitForConnectionAsync(); }
                        catch (IOException)
                        {
                            // A client can connect and disappear before the
                            // overlapped ConnectNamedPipe call even starts.
                            Close(listener, null);
                            listener = null;
                            listener = Listen(clients.Count == 0);
                        }
                    }
                    if (accepting != null && accepting.IsCompleted)
                    {
                        if (accepting.Status == TaskStatus.RanToCompletion && clients.Count < MaxReaders)
                        {
                            clients.Add(new Reader { Pipe = listener });
                            listener = null;
                            if (sampler == null)
                            {
                                lastFrame = lastObservation = now;
                                sampler = new Thread(SampleLoop) { IsBackground = true };
                                sampler.Start();
                            }
                        }
                        else
                        {
                            Close(listener, accepting);
                            listener = null;
                        }
                        listener = Listen(clients.Count == 0);
                        accepting = null;
                    }
                    byte[] frame = Interlocked.Exchange(ref latest, null);
                    if (frame != null) lastObservation = now;
                    else if (sampler != null && now - lastFrame >= 1400) frame = new byte[4];
                    if (frame != null) lastFrame = now;
                    for (int i = clients.Count - 1; i >= 0; --i)
                    {
                        Reader client = clients[i];
                        if (client.Send(frame, now)) continue;
                        Close(client.Pipe, client.Write);
                        clients.RemoveAt(i);
                    }
                    if (clients.Count != 0) emptySince = now;
                    else if (now - emptySince >= (sampler == null ? 10000 : 1100)) break;
                    if (sampler != null && now - lastObservation > 10000) break;
                    if (quit.WaitOne(75)) break;
                }
            }
            finally
            {
                quit.Set();
                Close(listener, accepting);
                foreach (Reader reader in clients) Close(reader.Pipe, reader.Write);
                clients.Clear();
                if (sampler == null || sampler.Join(600)) quit.Dispose();
            }
        }
    }
}
