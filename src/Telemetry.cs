using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Relay
{
    internal sealed class Sample
    {
        public Dictionary<string, double> Values = new Dictionary<string, double>();
        public Dictionary<string, string> Info = new Dictionary<string, string>();
        public List<ProcessRow> Processes = new List<ProcessRow>();
        public List<DriveRow> Drives = new List<DriveRow>();
        public double[] Cores = new double[0];
    }

    internal sealed class ProcessRow
    {
        public string Name;
        public int Id;
        public double Cpu, Memory;
    }

    internal sealed class DriveRow
    {
        public string Name, Label;
        public double Used, Total;
    }

    // All samples are independent. Windows supplies 100 ns time counters for
    // logical processors and processes, and 64-bit byte counters for adapters.
    internal sealed class Telemetry : IDisposable
    {
        const double GiB = 1073741824.0;
        readonly object gate = new object();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly string systemDrive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
        readonly Dictionary<string, string> machine = new Dictionary<string, string>();
        bool disposed;

        public Telemetry()
        {
            machine["drive"] = systemDrive;
            machine["os"] = Environment.OSVersion.VersionString;
            machine["cpu"] = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "CPU";
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    if (key != null)
                        machine["cpu"] = Convert.ToString(key.GetValue("ProcessorNameString", machine["cpu"])).Trim();
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (key != null)
                    {
                        int build = Convert.ToInt32(key.GetValue("CurrentBuildNumber"));
                        string product = Convert.ToString(key.GetValue("ProductName", "Windows"));
                        if (build >= 22000) product = product.Replace("Windows 10", "Windows 11");
                        machine["os"] = product + " " + key.GetValue("DisplayVersion", "") +
                                        "  " + build + "." + key.GetValue("UBR", 0);
                    }
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        public Sample Read(bool includeProcesses)
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("Telemetry");
                Sample s = new Sample();
                s.Info = new Dictionary<string, string>(machine);
                s.Values["uptime"] = GetTickCount64() / 1000.0;
                ReadMemory(s);
                ReadPower(s);
                ReadProcessors(s);
                ReadCounters(s);
                ReadNetwork(s);
                ReadDrives(s);
                if (includeProcesses) ReadProcesses(s);
                else if (processBuffer != IntPtr.Zero) ReleaseProcesses();
                return s;
            }
        }

        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        static void ReadPower(Sample s)
        {
            var power=IslandBattery.Read();
            s.Info["power"]=power.HasBattery?power.Status:
                power.PluggedIn==true?"交流供电":"供电未知";
            if(power.Percent>=0)s.Values["battery"]=power.Percent;
            if(power.Seconds>=0)s.Values["batteryTime"]=power.Seconds;
        }

        // This application targets x64. Native SIZE_T fields are eight bytes.
        [StructLayout(LayoutKind.Sequential)]
        struct PerformanceInfo
        {
            public int Size;
            public long CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable;
            public long SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
            public uint HandleCount, ProcessCount, ThreadCount;
        }

        [DllImport("psapi.dll")]
        static extern bool GetPerformanceInfo(out PerformanceInfo info, int size);

        static void ReadMemory(Sample s)
        {
            PerformanceInfo p;
            if (!GetPerformanceInfo(out p, Marshal.SizeOf(typeof(PerformanceInfo)))) return;
            var v = s.Values;
            double scale = p.PageSize / GiB;
            v["ramTotal"] = p.PhysicalTotal * scale;
            v["ramFree"] = p.PhysicalAvailable * scale;
            v["ramUsed"] = v["ramTotal"] - v["ramFree"];
            if (p.PhysicalTotal > 0) v["ram"] = 100.0 * v["ramUsed"] / v["ramTotal"];
            v["commitUsed"] = p.CommitTotal * scale;
            v["commitLimit"] = p.CommitLimit * scale;
            if (p.CommitLimit > 0) v["commit"] = 100.0 * p.CommitTotal / p.CommitLimit;
            v["cache"] = p.SystemCache * scale;
            v["handles"] = p.HandleCount;
            v["processes"] = p.ProcessCount;
            v["threads"] = p.ThreadCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CpuTimes
        {
            public long Idle, Kernel, User, Dpc, Interrupt;
            public uint InterruptCount;
        }

        [DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")]
        static extern int QueryProcessors(int type, [Out] CpuTimes[] times, int bytes, out int used);

        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        CpuTimes[] lastCpus;
        CpuTimes lastTotal;
        static double Percent(double value) { return Math.Max(0.0, Math.Min(100.0, value)); }

        static double Load(CpuTimes current, CpuTimes previous)
        {
            long elapsed = current.Kernel + current.User - previous.Kernel - previous.User;
            if (elapsed <= 0 || previous.Kernel == 0 || current.Idle < previous.Idle) return double.NaN;
            // Kernel time already includes time spent idle.
            return Percent(100.0 * (elapsed - current.Idle + previous.Idle) / elapsed);
        }

        void ReadProcessors(Sample s)
        {
            int count = Environment.ProcessorCount;
            var cores = new CpuTimes[count];
            int used, size = Marshal.SizeOf(typeof(CpuTimes));
            CpuTimes total = new CpuTimes();
            if (QueryProcessors(8, cores, size * count, out used) == 0 && used >= size)
            {
                count = Math.Min(count, used / size);
                bool ready = lastCpus != null && lastCpus.Length == cores.Length;
                if (ready) s.Cores = new double[count];
                for (int i = 0; i < count; i++)
                {
                    total.Idle += cores[i].Idle;
                    total.Kernel += cores[i].Kernel;
                    total.User += cores[i].User;
                    if (ready) s.Cores[i] = Load(cores[i], lastCpus[i]);
                }
                if (!ready) lastTotal = new CpuTimes();
                lastCpus = cores;
            }
            else
            {
                if (lastCpus != null) lastTotal = new CpuTimes();
                lastCpus = null;
                if (!GetSystemTimes(out total.Idle, out total.Kernel, out total.User)) return;
            }
            double cpu = Load(total, lastTotal);
            if (!double.IsNaN(cpu)) s.Values["cpu"] = cpu;
            s.Values["logical"] = count;
            lastTotal = total;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CounterValue { public uint Status; public double Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr handle);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        IntPtr query;
        readonly Dictionary<string, IntPtr> counters = new Dictionary<string, IntPtr>();
        long retryCounters;

        void AddCounter(string name, string path)
        {
            IntPtr handle;
            if (PdhAddEnglishCounter(query, path, IntPtr.Zero, out handle) == 0) counters[name] = handle;
        }

        void CloseCounters()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = IntPtr.Zero;
            counters.Clear();
        }

        void ReadCounters(Sample s)
        {
            if (query == IntPtr.Zero)
            {
                if (clock.ElapsedMilliseconds < retryCounters) return;
                retryCounters = clock.ElapsedMilliseconds + 30000;
                if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
                const string disk = @"\PhysicalDisk(_Total)\";
                AddCounter("read", disk + "Disk Read Bytes/sec");
                AddCounter("write", disk + "Disk Write Bytes/sec");
                AddCounter("active", disk + "% Idle Time");
                AddCounter("iops", disk + "Disk Transfers/sec");
                AddCounter("queue", disk + "Current Disk Queue Length");
                AddCounter("mhz", @"\Processor Information(_Total)\Processor Frequency");
                AddCounter("perf", @"\Processor Information(_Total)\% Processor Performance");
            }
            if (PdhCollectQueryData(query) != 0)
            {
                CloseCounters();
                return;
            }
            double mhz = double.NaN, perf = double.NaN;
            foreach (var entry in counters)
            {
                CounterValue result;
                // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100 preserves turbo frequencies.
                if (PdhGetFormattedCounterValue(entry.Value, 0x8200, IntPtr.Zero, out result) != 0 ||
                    result.Status > 1 || double.IsNaN(result.Value) || double.IsInfinity(result.Value)) continue;
                double n = result.Value;
                if (entry.Key == "mhz") mhz = n;
                else if (entry.Key == "perf") perf = n;
                else if (entry.Key == "active") s.Values["active"] = Percent(100 - n);
                else if (n >= 0) s.Values[entry.Key] = n;
            }
            if (mhz > 0)
            {
                // Use the performance ratio to include clock boosting when supported.
                s.Values["freq"] = mhz / 1000.0 * (perf > 0 ? perf / 100.0 : 1.0);
            }
        }

        readonly List<DriveRow> drives = new List<DriveRow>();
        long nextVolumeScan;
        void ReadDrives(Sample s)
        {
            if (clock.ElapsedMilliseconds >= nextVolumeScan)
            {
                nextVolumeScan = clock.ElapsedMilliseconds + 10000;
                drives.Clear();
                try
                {
                    foreach (var drive in DriveInfo.GetDrives())
                    {
                        try
                        {
                            if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                            long bytes = drive.TotalSize;
                            if (bytes <= 0) continue;
                            DriveRow row = new DriveRow {
                                Name = drive.Name.TrimEnd('\\'), Label = "",
                                Total = bytes / GiB, Used = (bytes - drive.TotalFreeSpace) / GiB
                            };
                            drives.Add(row);
                            row.Label = drive.VolumeLabel;
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            foreach (var drive in drives)
            {
                s.Drives.Add(new DriveRow { Name = drive.Name, Label = drive.Label, Used = drive.Used, Total = drive.Total });
                if (!String.Equals(drive.Name, systemDrive, StringComparison.OrdinalIgnoreCase)) continue;
                s.Values["diskTotal"] = drive.Total;
                s.Values["diskUsed"] = drive.Used;
                s.Values["diskFree"] = drive.Total - drive.Used;
                s.Values["disk"] = 100.0 * drive.Used / drive.Total;
            }
        }

        NetworkInterface adapter;
        string address;
        long nextNetworkScan, lastRx, lastTx, lastNetworkTime;

        void ChooseNetwork()
        {
            NetworkInterface best = null;
            int bestScore = -1;
            string ip = "";
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                try
                {
                    var props = nic.GetIPProperties();
                    string ipv4 = "", ipv6 = "";
                    foreach (var u in props.UnicastAddresses)
                    {
                        if (IPAddress.IsLoopback(u.Address)) continue;
                        if (u.Address.AddressFamily == AddressFamily.InterNetwork) ipv4 = u.Address.ToString();
                        if (u.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                            !u.Address.IsIPv6LinkLocal) ipv6 = u.Address.ToString();
                    }
                    if (ipv4.Length == 0 && ipv6.Length == 0) continue;
                    // Count one interface, preferring a connected physical adapter.
                    // Adding VPN and transport counters would count traffic twice.
                    int score = props.GatewayAddresses.Count > 0 ? 16 : 0;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet) score += 8;
                    if (ipv4.Length > 0 && !ipv4.StartsWith("169.254.", StringComparison.Ordinal)) score += 2;
                    if (score <= bestScore) continue;
                    best = nic;
                    bestScore = score;
                    ip = ipv4.Length > 0 ? ipv4 : ipv6;
                }
                catch (NetworkInformationException) { }
            }
            if (best == null || adapter == null || adapter.Id != best.Id) lastNetworkTime = 0;
            adapter = best;
            address = ip;
            nextNetworkScan = clock.ElapsedMilliseconds + (adapter == null ? 3000 : 10000);
        }

        void ReadNetwork(Sample s)
        {
            try
            {
                if (clock.ElapsedMilliseconds >= nextNetworkScan) ChooseNetwork();
                if (adapter == null) { s.Info["net"] = "未连接"; return; }
                var stats = adapter.GetIPStatistics();
                long now = clock.ElapsedTicks;
                double elapsed = (now - lastNetworkTime) / (double)Stopwatch.Frequency;
                long rx = stats.BytesReceived, tx = stats.BytesSent;
                if (lastNetworkTime > 0 && elapsed > 0 && rx >= lastRx && tx >= lastTx)
                {
                    s.Values["down"] = (rx - lastRx) / elapsed;
                    s.Values["up"] = (tx - lastTx) / elapsed;
                }
                lastRx = rx;
                lastTx = tx;
                lastNetworkTime = now;
                s.Values["rx"] = rx;
                s.Values["tx"] = tx;
                s.Values["rxPackets"] = stats.UnicastPacketsReceived + stats.NonUnicastPacketsReceived;
                s.Values["txPackets"] = stats.UnicastPacketsSent + stats.NonUnicastPacketsSent;
                if (adapter.Speed > 0) s.Values["link"] = adapter.Speed / 1000000.0;
                s.Info["net"] = adapter.Name;
                s.Info["adapter"] = adapter.Description;
                s.Info["ip"] = address;
            }
            catch (NetworkInformationException)
            {
                adapter = null;
                lastNetworkTime = 0;
                nextNetworkScan = clock.ElapsedMilliseconds + 1500;
            }
        }

        [DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")]
        static extern int QueryProcesses(int type, IntPtr buffer, int size, out int needed);

        // Prefix of SYSTEM_PROCESS_INFORMATION. Read only process statistics,
        // never opening a handle to any of the listed processes.
        [StructLayout(LayoutKind.Sequential)]
        struct ProcessInfo
        {
            public int Next, Threads;
            public long PrivateWorkingSet;
            public uint HardFaults, ThreadPeak;
            public long Cycles, Created, User, Kernel;
            public ushort NameLength, NameCapacity;
            public IntPtr Name;
            public int Priority;
            public IntPtr Pid, ParentPid;
            public int Handles, Session;
            public long Key, VirtualPeak, Virtual;
            public uint PageFaults;
            public long WorkingSetPeak, WorkingSet;
        }

        struct ProcTime { public long Created, Elapsed; }
        Dictionary<int, ProcTime> lastProcesses = new Dictionary<int, ProcTime>();
        IntPtr processBuffer;
        int processBufferSize;
        long lastProcessTime;

        void ReleaseProcesses()
        {
            if (processBuffer != IntPtr.Zero) Marshal.FreeHGlobal(processBuffer);
            processBuffer = IntPtr.Zero;
            processBufferSize = 0;
            lastProcessTime = 0;
            lastProcesses.Clear();
        }

        void ReadProcesses(Sample s)
        {
            int size = Marshal.SizeOf(typeof(ProcessInfo));
            int used = 0;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                int status = QueryProcesses(5, processBuffer, processBufferSize, out used);
                if (status == 0) break;
                if (status != unchecked((int)0xc0000004) || used < 0 || used > 128 * 1024 * 1024) return;
                if (attempt == 3) return;
                int capacity = Math.Max(processBufferSize + 262144, used + 262144);
                var buffer = Marshal.AllocHGlobal(capacity);
                if (processBuffer != IntPtr.Zero) Marshal.FreeHGlobal(processBuffer);
                processBuffer = buffer;
                processBufferSize = capacity;
            }
            if (used < size || used > processBufferSize) return;
            long now = clock.ElapsedTicks;
            double available = (now - lastProcessTime) / (double)Stopwatch.Frequency *
                               TimeSpan.TicksPerSecond * Environment.ProcessorCount;
            var next = new Dictionary<int, ProcTime>(lastProcesses.Count + 32);
            for (int offset = 0; offset <= used - size; )
            {
                var p = (ProcessInfo)Marshal.PtrToStructure(IntPtr.Add(processBuffer, offset), typeof(ProcessInfo));
                int id = p.Pid.ToInt32();
                if (id != 0)
                {
                    long start = p.Name.ToInt64() - processBuffer.ToInt64();
                    string name = start >= 0 && p.NameLength > 0 && start <= used - p.NameLength
                        ? Marshal.PtrToStringUni(p.Name, p.NameLength / 2) : "PID " + id;
                    long elapsed = p.User + p.Kernel;
                    ProcTime previous;
                    double cpu = double.NaN;
                    if (available > 0 && lastProcesses.TryGetValue(id, out previous) &&
                        p.Created == previous.Created && elapsed >= previous.Elapsed)
                        cpu = Percent(100.0 * (elapsed - previous.Elapsed) / available);
                    next[id] = new ProcTime { Created = p.Created, Elapsed = elapsed };
                    s.Processes.Add(new ProcessRow { Id = id, Name = name, Cpu = cpu, Memory = p.WorkingSet / 1048576.0 });
                }
                if (p.Next < size || p.Next > used - offset) break;
                offset += p.Next;
            }
            lastProcesses = next;
            lastProcessTime = now;
            s.Processes.Sort(delegate(ProcessRow a, ProcessRow b)
            {
                int cmp = b.Cpu.CompareTo(a.Cpu);
                return cmp != 0 ? cmp : b.Memory.CompareTo(a.Memory);
            });
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                CloseCounters();
                ReleaseProcesses();
            }
        }
    }
}
