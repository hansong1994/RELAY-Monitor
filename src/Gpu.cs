using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Relay
{
    // All acquisition is synchronous on the sampler thread. No subprocesses,
    // per-frame WMI calls, driver installation or changes to GPU settings.
    internal sealed class Gpu : IDisposable
    {
        const double GiB = 1073741824d;
        readonly object gate = new object();
        bool disposed;
        DateTime retryAt;
        Nvml nv;
        WindowsGpu windows;
        GpuAdapters adapters;

        public void Read(Dictionary<string, double> values, Dictionary<string, string> info)
        {
            lock (gate)
            {
                if (disposed || DateTime.UtcNow < retryAt) return;
                try
                {
                    if (adapters != null && !adapters.Current())
                    {
                        Reset();
                        retryAt = DateTime.MinValue;
                    }
                    if (adapters == null)
                    {
                        adapters = new GpuAdapters();
                        if (!adapters.Open()) { Reset(); return; }
                        var selected = adapters.Selected;
                        if (selected.Vendor == "NVIDIA" && selected.Pci != null)
                        {
                            nv = new Nvml();
                            if (!nv.Open(selected))
                            {
                                nv.Dispose();
                                nv = null;
                            }
                        }
                        windows = new WindowsGpu();
                        windows.Open(selected, nv == null);
                    }
                    adapters.DescribeSelection(info);
                    bool native = nv != null && nv.Read(values, info);
                    bool valid = windows.Read(values, info, adapters, native);
                    if (!valid || (nv != null && !native)) Reset();
                }
                catch (Exception) { Reset(); }
            }
        }

        void Reset()
        {
            if (nv != null) nv.Dispose();
            if (windows != null) windows.Dispose();
            if (adapters != null) adapters.Dispose();
            nv = null;
            windows = null;
            adapters = null;
            retryAt = DateTime.UtcNow.AddSeconds(30);
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                Reset();
            }
        }

        static void Memory(Dictionary<string, double> values, double used, double total)
        {
            if (used >= 0) values["vramUsed"] = used / GiB;
            if (total <= 0) return;
            values["vramTotal"] = total / GiB;
            if (used < 0 || used > total) return;
            values["vram"] = 100 * used / total;
            values["vramFree"] = (total - used) / GiB;
        }

        sealed class Nvml : IDisposable
        {
            // Native x64 NVML ABI. Resolve optional entry points once from a
            // specific driver path, never the current directory or PATH.
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
            static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
            [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
            static extern IntPtr GetProcAddress(IntPtr library, string name);
            [DllImport("kernel32.dll")]
            static extern bool FreeLibrary(IntPtr library);

            [StructLayout(LayoutKind.Sequential)]
            struct MemoryData { public ulong Total, Free, Used; }
            [StructLayout(LayoutKind.Sequential)]
            struct MemoryData2 { public uint Version; public ulong Total, Reserved, Free, Used; }
            [StructLayout(LayoutKind.Sequential)]
            struct UsageData { public uint Gpu, Memory; }
            delegate int NoArgs();
            [StructLayout(LayoutKind.Explicit, Size = 68)]
            struct PciInfo { [FieldOffset(28)] public uint DeviceId; }
            delegate int FindDevice([MarshalAs(UnmanagedType.LPStr)] string bus, out IntPtr handle);
            delegate int GetPci(IntPtr handle, out PciInfo info);
            delegate int Version(StringBuilder buffer, uint length);
            delegate int GetMemory(IntPtr handle, out MemoryData bytes);
            delegate int GetMemory2(IntPtr handle, ref MemoryData2 bytes);
            delegate int GetUsage(IntPtr handle, out UsageData percent);
            delegate int GetValue(IntPtr handle, out uint value);
            delegate int GetSensor(IntPtr handle, uint kind, out uint value);
            delegate int GetCodec(IntPtr handle, out uint percent, out uint period);

            IntPtr library, device;
            NoArgs shutdown;
            GetMemory memory;
            GetMemory2 memory2;
            GetUsage usage;
            GetValue power, fan;
            GetSensor temperature, clock;
            GetCodec encode, decode;
            bool initialized;
            string driver;

            T Load<T>(string function) where T : class
            {
                IntPtr p = GetProcAddress(library, function);
                return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
            }

            public bool Open(GpuAdapters.Device selected)
            {
                string[] paths = {
                    Path.Combine(Environment.SystemDirectory, "nvml.dll"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                 @"NVIDIA Corporation\NVSMI\nvml.dll")
                };
                foreach (string path in paths)
                {
                    if (!Path.IsPathRooted(path) || !File.Exists(path)) continue;
                    // LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32
                    library = LoadLibraryEx(path, IntPtr.Zero, 0x900);
                    if (library != IntPtr.Zero) break;
                }
                if (library == IntPtr.Zero) return false;
                NoArgs init = Load<NoArgs>("nvmlInit_v2");
                shutdown = Load<NoArgs>("nvmlShutdown");
                FindDevice find = Load<FindDevice>("nvmlDeviceGetHandleByPciBusId_v2");
                GetPci pci = Load<GetPci>("nvmlDeviceGetPciInfo_v3");
                usage = Load<GetUsage>("nvmlDeviceGetUtilizationRates");
                if (init == null || shutdown == null || find == null || usage == null || pci == null || init() != 0) return false;
                initialized = true;
                // NVML ordinal zero need not equal DXGI ordinal zero. Never
                // substitute a different card if PCI identity is unavailable.
                PciInfo identity;
                if (find(selected.Pci, out device) != 0 || pci(device, out identity) != 0 ||
                    identity.DeviceId != (selected.DeviceId << 16 | selected.VendorId)) return false;
                UsageData result;
                if (usage(device, out result) == 3) return false; // NVML_ERROR_NOT_SUPPORTED

                Version getVersion = Load<Version>("nvmlSystemGetDriverVersion");
                var buffer = new StringBuilder(256);
                if (getVersion != null && getVersion(buffer, 256) == 0) driver = buffer.ToString().Trim();
                memory = Load<GetMemory>("nvmlDeviceGetMemoryInfo");
                memory2 = Load<GetMemory2>("nvmlDeviceGetMemoryInfo_v2");
                power = Load<GetValue>("nvmlDeviceGetPowerUsage");
                fan = Load<GetValue>("nvmlDeviceGetFanSpeed");
                temperature = Load<GetSensor>("nvmlDeviceGetTemperature");
                clock = Load<GetSensor>("nvmlDeviceGetClockInfo");
                encode = Load<GetCodec>("nvmlDeviceGetEncoderUtilization");
                decode = Load<GetCodec>("nvmlDeviceGetDecoderUtilization");
                return true;
            }

            public bool Read(Dictionary<string, double> v, Dictionary<string, string> info)
            {
                if (!String.IsNullOrEmpty(driver)) info["driver"] = driver;
                UsageData u;
                int status = usage(device, out u);
                if (status == 0)
                {
                    if (u.Gpu <= 100) v["gpu"] = u.Gpu;
                    if (u.Memory <= 100) v["gpuMemLoad"] = u.Memory;
                }
                else if (status == 15 || status == 1) return false; // lost device / driver reset

                MemoryData bytes;
                var m = new MemoryData2 { Version = (2u << 24) | 40u };
                if (memory2 != null && memory2(device, ref m) == 0 && m.Used <= m.Total)
                {
                    Memory(v, m.Used, m.Total);
                    if (m.Free <= m.Total) v["vramFree"] = m.Free / GiB;
                }
                else if (memory != null && memory(device, out bytes) == 0 && bytes.Used <= bytes.Total)
                    Memory(v, bytes.Used, bytes.Total);

                uint x, period;
                if (temperature != null && temperature(device, 0, out x) == 0 && x > 0 && x < 200) v["gpuTemp"] = x;
                if (power != null && power(device, out x) == 0 && x != uint.MaxValue) v["gpuPower"] = x / 1000d;
                if (clock != null && clock(device, 0, out x) == 0 && x != uint.MaxValue) v["gpuClock"] = x;
                if (clock != null && clock(device, 2, out x) == 0 && x != uint.MaxValue) v["gpuMemClock"] = x;
                if (fan != null && fan(device, out x) == 0 && x != uint.MaxValue) v["gpuFan"] = x;
                if (encode != null && encode(device, out x, out period) == 0 && x <= 100) v["gpuEncode"] = x;
                if (decode != null && decode(device, out x, out period) == 0 && x <= 100) v["gpuDecode"] = x;
                return status == 0 || v.ContainsKey("vramTotal");
            }

            public void Dispose()
            {
                if (initialized) { shutdown(); initialized = false; }
                if (library != IntPtr.Zero) { FreeLibrary(library); library = IntPtr.Zero; }
            }
        }

        // WDDM supplies shared usage on all GPUs. Engine counters are needed
        // only on machines without an exact NVML device match.
        sealed class WindowsGpu : IDisposable
        {
            [DllImport("pdh.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            static extern uint PdhOpenQuery(string file, IntPtr data, out IntPtr query);
            [DllImport("pdh.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
            [DllImport("pdh.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            static extern uint PdhCollectQueryData(IntPtr query);
            [DllImport("pdh.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr items);
            [DllImport("pdh.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            static extern uint PdhCloseQuery(IntPtr query);

            // D3DKMT adapter and node performance information, WDDM 2.4+.
            [StructLayout(LayoutKind.Sequential)]
            struct OpenData { public uint Low, High, Handle; }
            [StructLayout(LayoutKind.Sequential)]
            struct QueryData { public uint Handle, Type; public IntPtr Data; public uint Size; }
            [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref OpenData data);
            [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QueryData data);
            [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);

            IntPtr query, engines, memory, shared, buffer;
            uint capacity, handle;
            GpuAdapters.Device gpu;
            string luid;
            readonly byte[] perfData = new byte[64];
            readonly Dictionary<string, double> loads = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            int failures;

            public void Open(GpuAdapters.Device selected, bool full)
            {
                gpu = selected;
                luid = gpu.CounterId;
                if (PdhOpenQuery(null, IntPtr.Zero, out query) == 0)
                {
                    if (full && PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines) != 0)
                        engines = IntPtr.Zero;
                    if (PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out memory) != 0)
                        memory = IntPtr.Zero;
                    if (PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Shared Usage", IntPtr.Zero, out shared) != 0)
                        shared = IntPtr.Zero;
                }
                try
                {
                    OpenData data = new OpenData { Low = gpu.Low, High = gpu.High };
                    if (D3DKMTOpenAdapterFromLuid(ref data) == 0) handle = data.Handle;
                }
                catch (EntryPointNotFoundException) { }
            }

            uint Fetch(IntPtr counter)
            {
                if (counter == IntPtr.Zero) return 0;
                const uint format = 0x200 | 0x8000; // DOUBLE | NOCAP100
                const uint moreData = 0x800007D2;
                uint size = capacity, count;
                uint code = PdhGetFormattedCounterArray(counter, format, ref size, out count, buffer);
                if (code == moreData)
                {
                    size = 0;
                    if (PdhGetFormattedCounterArray(counter, format, ref size, out count, IntPtr.Zero) != moreData ||
                        size == 0 || size > 32 * 1024 * 1024) return 0;
                    size += 4096;
                    var replacement = Marshal.AllocHGlobal((int)size);
                    if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                    buffer = replacement;
                    capacity = size;
                    code = PdhGetFormattedCounterArray(counter, format, ref size, out count, buffer);
                }
                // PDH_FMT_COUNTERVALUE_ITEM_W is 24 bytes on x64.
                return code == 0 && count <= capacity / 24 ? count : 0;
            }

            double Collect(IntPtr counter, bool utilization)
            {
                uint count = Fetch(counter);
                double highest = -1;
                if (utilization) loads.Clear();
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = IntPtr.Add(buffer, 24 * i);
                    uint status = unchecked((uint)Marshal.ReadInt32(item, 8));
                    if (status > 1) continue;
                    double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
                    if (Double.IsNaN(value) || Double.IsInfinity(value) || value < 0) continue;
                    string instance = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                    if (instance == null) continue;
                    int start = instance.IndexOf(luid, StringComparison.OrdinalIgnoreCase);
                    if (start < 0) continue;
                    if (!utilization) return value;
                    // Sum processes sharing the same engine, then take the
                    // busiest engine. Summing different engines can exceed 100%.
                    string engine = instance.Substring(start + luid.Length);
                    double previous;
                    loads.TryGetValue(engine, out previous);
                    loads[engine] = previous + value;
                    highest = Math.Max(highest, previous + value);
                }
                return highest;
            }

            void ReadDriver(Dictionary<string, double> v)
            {
                if (handle == 0) return;
                GCHandle pin = GCHandle.Alloc(perfData, GCHandleType.Pinned);
                try
                {
                    Array.Clear(perfData, 0, perfData.Length);
                    var d = new QueryData { Handle = handle, Type = 62, Data = pin.AddrOfPinnedObject(), Size = 64 };
                    if (D3DKMTQueryAdapterInfo(ref d) == 0)
                    {
                        uint temp = BitConverter.ToUInt32(perfData, 56);
                        ulong memClock = BitConverter.ToUInt64(perfData, 8);
                        if (!v.ContainsKey("gpuTemp") && temp > 0 && temp < 2000) v["gpuTemp"] = temp / 10d;
                        if (!v.ContainsKey("gpuMemClock") && memClock > 0 && memClock < 100000000000UL) v["gpuMemClock"] = memClock / 1000000d;
                    }
                    d.Type = 61;
                    d.Size = 56;
                    Array.Clear(perfData, 0, perfData.Length);
                    if (D3DKMTQueryAdapterInfo(ref d) == 0)
                    {
                        ulong clock = BitConverter.ToUInt64(perfData, 8);
                        if (!v.ContainsKey("gpuClock") && clock > 0 && clock < 100000000000UL) v["gpuClock"] = clock / 1000000d;
                    }
                }
                finally { pin.Free(); }
            }

            public bool Read(Dictionary<string, double> v, Dictionary<string, string> info, GpuAdapters adapters, bool native)
            {
                double used = -1, busy = -1, sharedBytes = -1;
                if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
                {
                    sharedBytes = Collect(shared, false);
                    if (!v.ContainsKey("vramTotal")) used = Collect(memory, false);
                    if (!native) busy = Collect(engines, true);
                    if (busy >= 0) v["gpu"] = Math.Min(100d, busy);
                }
                if (sharedBytes < 0) sharedBytes = adapters.SharedUsage();
                if (sharedBytes >= 0) v["gpuShared"] = sharedBytes / GiB;
                if (!v.ContainsKey("vramTotal")) Memory(v, used, gpu.Dedicated);
                bool nvTemp = v.ContainsKey("gpuTemp");
                if (!nvTemp || !v.ContainsKey("gpuClock") || !v.ContainsKey("gpuMemClock")) ReadDriver(v);
                if (v.ContainsKey("gpuTemp")) info["gpuTempSource"] = nvTemp ? "NVIDIA NVML" : "Windows WDDM";
                info["gpuSource"] = !native ? "Windows WDDM" : sharedBytes >= 0 ? "NVML + WDDM" : "NVML";
                if (native || sharedBytes >= 0 || used >= 0 || busy >= 0 || v.ContainsKey("gpuTemp")) failures = 0;
                else failures++;
                return failures < 10;
            }

            public void Dispose()
            {
                if (query != IntPtr.Zero) { PdhCloseQuery(query); query = IntPtr.Zero; }
                if (buffer != IntPtr.Zero) { Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; }
                if (handle != 0) { D3DKMTCloseAdapter(ref handle); handle = 0; }
            }
        }
    }
}
