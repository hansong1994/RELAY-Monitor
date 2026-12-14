using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Relay
{
    // All backends refer to the same DXGI adapter LUID. PCI addresses are
    // needed only to associate an NVIDIA driver device with its DXGI record.
    internal sealed class GpuAdapters : IDisposable
    {
        internal sealed class Device
        {
            internal string Name, Vendor, Kind, Pci, Driver;
            internal uint VendorId, DeviceId, Low, High;
            internal ulong Dedicated, Shared;
            internal ulong Luid { get { return ((ulong)High << 32) | Low; } }
            internal string CounterId
            {
                get { return String.Format(CultureInfo.InvariantCulture, "luid_0x{0:x8}_0x{1:x8}_phys_", High, Low); }
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Description
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
            public uint Vendor, Device, SubSystem, Revision;
            public UIntPtr Dedicated, System, Shared;
            public uint Low, High, Flags;
        }
        [DllImport("dxgi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
        [DllImport("dxcore.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int DXCoreCreateAdapterFactory(ref Guid iid, out IntPtr factory);
        delegate int EnumAdapter(IntPtr factory, uint index, out IntPtr adapter);
        delegate int Describe(IntPtr adapter, out Description description);
        delegate int IsCurrent(IntPtr factory);
        delegate int GetByLuid(IntPtr factory, ref ulong luid, ref Guid iid, out IntPtr adapter);
        delegate int GetProperty(IntPtr adapter, uint property, UIntPtr size, out ulong result);
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryUsage { public ulong Committed, Resident; }
        delegate int QueryState(IntPtr adapter, uint state, UIntPtr inputSize, ref ulong input, UIntPtr outputSize, out MemoryUsage output);
        [StructLayout(LayoutKind.Sequential)]
        struct AdapterHandle { public uint Low, High, Handle; }
        [StructLayout(LayoutKind.Sequential)]
        struct Query { public uint Handle, Type; public IntPtr Data; public uint Size; }
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref AdapterHandle data);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query data);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);

        static T Method<T>(IntPtr obj, int index) where T : class
        {
            IntPtr slot = Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), index * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(slot, typeof(T)) as T;
        }

        IntPtr factory, coreFactory, coreDevice;
        readonly List<Device> list = new List<Device>();
        internal Device Selected { get; private set; }
        internal IEnumerable<Device> Devices { get { return list; } }
        string summary, vendorCount;
        long checkAt;

        internal bool Current()
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (now < checkAt) return true;
            checkAt = now + 10L * System.Diagnostics.Stopwatch.Frequency;
            return factory != IntPtr.Zero && Method<IsCurrent>(factory, 13)(factory) != 0;
        }

        internal bool Open()
        {
            var dxgi = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            if (CreateDXGIFactory1(ref dxgi, out factory) != 0) return false;
            try
            {
                var core = new Guid("78ee5945-c36e-4b13-a669-005dd11c0f06");
                if (DXCoreCreateAdapterFactory(ref core, out coreFactory) != 0) coreFactory = IntPtr.Zero;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }

            bool complete = false, missingDescription = false;
            var seen = new HashSet<ulong>();
            var next = Method<EnumAdapter>(factory, 12);
            for (uint i = 0; i < 64; ++i)
            {
                IntPtr current;
                int result = next(factory, i, out current);
                if (result != 0)
                {
                    complete = result == unchecked((int)0x887a0002); // DXGI_ERROR_NOT_FOUND
                    break;
                }
                try
                {
                    Description item;
                    if (Method<Describe>(current, 10)(current, out item) != 0)
                    {
                        missingDescription = true;
                        continue;
                    }
                    if ((item.Flags & 3) != 0 || String.IsNullOrWhiteSpace(item.Name)) continue;
                    var gpu = new Device
                    {
                        Name = item.Name.Trim(), Low = item.Low, High = item.High, VendorId = item.Vendor,
                        DeviceId = item.Device, Dedicated = item.Dedicated.ToUInt64(), Shared = item.Shared.ToUInt64(),
                        Vendor = item.Vendor == 0x8086 ? "Intel" : item.Vendor == 0x10de ? "NVIDIA" :
                                 item.Vendor == 0x1002 || item.Vendor == 0x1022 ? "AMD" : "未识别"
                    };
                    if (gpu.Luid == 0 || !seen.Add(gpu.Luid)) continue;
                    bool? hardware = null, integrated = null;
                    ReadCore(gpu, ref hardware, ref integrated);
                    uint? flags = DriverType(gpu);
                    if (!Physical(gpu, hardware, flags)) continue;
                    gpu.Kind = Classify(gpu, integrated, flags);
                    list.Add(gpu);
                }
                finally { Marshal.Release(current); }
            }
            Selected = Choose(list);
            if (Selected == null) return false;
            coreDevice = CoreAdapter(Selected.Luid);
            var captions = new List<string>();
            int count = 0;
            foreach (var gpu in list)
            {
                if (gpu.Vendor == Selected.Vendor) ++count;
                captions.Add(gpu.Name + "（" + gpu.Kind + "）");
            }
            summary = String.Join("  /  ", captions);
            if (complete && !missingDescription && Selected.Vendor != "未识别")
                vendorCount = count.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        internal void DescribeSelection(Dictionary<string, string> info)
        {
            info["gpu"] = Selected.Name;
            info["gpuVendor"] = Selected.Vendor;
            info["gpuKind"] = Selected.Kind;
            info["gpuAdapters"] = summary;
            if (vendorCount != null) info["gpuVendorCount"] = vendorCount;
            if (!String.IsNullOrEmpty(Selected.Driver)) info["driver"] = Selected.Driver;
        }

        static bool Physical(Device gpu, bool? hardware, uint? flags)
        {
            // Require rendering capability and reject software, indirect
            // display and paravirtualized adapters when the driver reports it.
            if (hardware == false || (flags.HasValue && (flags.Value & 0xc5) != 1)) return false;
            if (gpu.VendorId == 0x1414 || gpu.VendorId == 0x15ad || gpu.VendorId == 0x80ee ||
                gpu.VendorId == 0x1af4 || gpu.VendorId == 0x1b36 || gpu.VendorId == 0x1ab8) return false;
            string name = gpu.Name.ToLowerInvariant();
            return !name.Contains("virtual") && !name.Contains("remote display") && !name.Contains("idddriver") &&
                   !name.Contains("iddriver") && !name.Contains("indirect display") &&
                   !name.Contains("basic render") && !name.Contains("basic display") && !name.Contains("displaylink");
        }

        static string Classify(Device gpu, bool? integrated, uint? flags)
        {
            // DXCore IsIntegrated is authoritative even for an Intel Arc dGPU
            // or an iGPU with a large firmware-reserved memory allocation.
            if (integrated.HasValue) return integrated.Value ? "核显" : "独显";
            uint type = flags.GetValueOrDefault() & 0x30;
            if (type == 0x20) return "核显";
            if (type == 0x10) return "独显";
            string n = gpu.Name.ToLowerInvariant();
            if (gpu.Vendor == "Intel" && (n.Contains("uhd graphics") || n.Contains("hd graphics") ||
                (n.Contains("iris") && !n.Contains("max")))) return "核显";
            if (gpu.Vendor == "NVIDIA" && (n.Contains("geforce") || n.Contains("quadro") || n.Contains("rtx"))) return "独显";
            if (gpu.Vendor == "AMD" && (n.Contains("radeon(tm) graphics") || n.Contains("radeon graphics"))) return "核显";
            if (gpu.Vendor == "AMD" && n.Contains("radeon rx ") && gpu.Dedicated >= 2147483648UL) return "独显";
            return "未识别";
        }

        internal static Device Choose(IEnumerable<Device> devices)
        {
            Device best = null;
            int rank = -1;
            foreach (var gpu in devices)
            {
                // DXGI enumeration starts with the primary display. Prefer a
                // discrete card, keeping the first card in each class.
                int score = gpu.Kind == "独显" ? 3 : gpu.Kind == "核显" ? 1 : gpu.Dedicated >= 2147483648UL ? 2 : 0;
                if (score > rank) { rank = score; best = gpu; }
            }
            return best;
        }

        IntPtr CoreAdapter(ulong luid)
        {
            if (coreFactory == IntPtr.Zero) return IntPtr.Zero;
            var iid = new Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e");
            IntPtr adapter;
            return Method<GetByLuid>(coreFactory, 4)(coreFactory, ref luid, ref iid, out adapter) == 0
                ? adapter : IntPtr.Zero;
        }

        void ReadCore(Device gpu, ref bool? hardware, ref bool? integrated)
        {
            IntPtr core = CoreAdapter(gpu.Luid);
            if (core == IntPtr.Zero) return;
            try
            {
                var get = Method<GetProperty>(core, 6);
                ulong result;
                if (get(core, 11, (UIntPtr)1, out result) == 0) hardware = (result & 255) != 0;
                if (get(core, 12, (UIntPtr)1, out result) == 0) integrated = (result & 255) != 0;
                if (get(core, 1, (UIntPtr)8, out result) == 0 && result != 0)
                    gpu.Driver = DriverVersion(result);
            }
            finally { Marshal.Release(core); }
        }

        static string DriverVersion(ulong version)
        {
            return String.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.{3}",
                version >> 48, (version >> 32) & 65535, (version >> 16) & 65535, version & 65535);
        }

        // Fallback for machines with unavailable or disabled PDH counters.
        // Resident shared bytes are current usage, not the DXGI capacity.
        internal double SharedUsage()
        {
            if (coreDevice == IntPtr.Zero) return -1;
            ulong input = 1UL << 32; // PhysicalAdapterIndex=0, MemoryType=Shared
            MemoryUsage output;
            if (Method<QueryState>(coreDevice, 9)(coreDevice, 2, (UIntPtr)8, ref input, (UIntPtr)16, out output) != 0)
                return -1;
            return output.Resident;
        }

        static uint? DriverType(Device gpu)
        {
            var data = new AdapterHandle { Low = gpu.Low, High = gpu.High };
            try
            {
                if (D3DKMTOpenAdapterFromLuid(ref data) != 0) return null;
                var q = new Query { Handle = data.Handle, Type = 15, Size = 4, Data = Marshal.AllocHGlobal(12) };
                try
                {
                    uint? flags = null;
                    if (D3DKMTQueryAdapterInfo(ref q) == 0) flags = unchecked((uint)Marshal.ReadInt32(q.Data));
                    if (gpu.Driver == null)
                    {
                        q.Type = 49; // KMTQAITYPE_KMD_DRIVER_VERSION for systems without DXCore
                        q.Size = 8;
                        if (D3DKMTQueryAdapterInfo(ref q) == 0)
                        {
                            ulong version = unchecked((ulong)Marshal.ReadInt64(q.Data));
                            if (version != 0) gpu.Driver = DriverVersion(version);
                        }
                    }
                    if (gpu.Vendor == "NVIDIA")
                    {
                        q.Type = 6; // KMTQAITYPE_ADAPTERADDRESS
                        q.Size = 12;
                        if (D3DKMTQueryAdapterInfo(ref q) == 0)
                        {
                            int bus = Marshal.ReadInt32(q.Data), slot = Marshal.ReadInt32(q.Data, 4);
                            int function = Marshal.ReadInt32(q.Data, 8);
                            if (bus >= 0 && bus <= 255 && slot >= 0 && slot <= 31 && function >= 0 && function <= 7)
                                gpu.Pci = String.Format(CultureInfo.InvariantCulture, "00000000:{0:X2}:{1:X2}.{2}", bus, slot, function);
                        }
                    }
                    return flags;
                }
                finally
                {
                    Marshal.FreeHGlobal(q.Data);
                    D3DKMTCloseAdapter(ref data.Handle);
                }
            }
            catch (EntryPointNotFoundException) { return null; }
        }

        public void Dispose()
        {
            if (coreDevice != IntPtr.Zero) { Marshal.Release(coreDevice); coreDevice = IntPtr.Zero; }
            if (coreFactory != IntPtr.Zero) { Marshal.Release(coreFactory); coreFactory = IntPtr.Zero; }
            if (factory != IntPtr.Zero) { Marshal.Release(factory); factory = IntPtr.Zero; }
        }
    }
}
