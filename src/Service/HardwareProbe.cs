using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace RelayService
{
    // Keep one LHM session across samples. CPU package power uses the delta
    // between observations, and opening the GPU backends is relatively costly.
    internal sealed class HardwareProbe : IDisposable
    {
        readonly object gate = new object();
        readonly Computer computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
        bool disposed;

        const RegexOptions Rules = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        static readonly Regex Device = new Regex(
            @"\A/(?:intelcpu|amdcpu|genericcpu|gpu-amd|gpu-nvidia|gpu-intel(?:-integrated)?)/(?:[0-9]{1,10}|0x[0-9a-f]{4})\z", Rules);
        static readonly Regex Reading = new Regex(@"\A/(?:temperature|power)/[0-9]{1,6}\z", Rules);
        static readonly Regex CpuTemperature = new Regex(
            @"\A(?:(?:CPU |)Package|(?:CPU|Core) \(Tctl/Tdie\)|(?:CPU|Core) \(Tdie\)|(?:CPU|Core) \(Tctl\)|" +
            @"Core (?:Max|Average|\(Average\))|CPU(?: Cores?)?|(?:CPU |P-|E-)?Core #[0-9]{1,4})\z", Rules);
        static readonly Regex PackagePower = new Regex(@"\A(?:Package|CPU Package|CPU Package Power)\z", Rules);

        internal string Sample()
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("HardwareProbe");
                computer.Open(); // Idempotent while this instance is open.
                var output = new StringBuilder(1024);
                foreach (IHardware hardware in computer.Hardware)
                    ReadDevice(hardware, output);
                return output.ToString();
            }
        }

        static void ReadDevice(IHardware hardware, StringBuilder output)
        {
            HardwareType type = hardware.HardwareType;
            bool cpu = type == HardwareType.Cpu;
            if (!cpu && type != HardwareType.GpuIntel && type != HardwareType.GpuAmd && type != HardwareType.GpuNvidia)
                return;
            string device = hardware.Identifier.ToString().ToLowerInvariant();
            if (!Device.IsMatch(device)) return;
            bool coreListed = false;
            try
            {
                hardware.Update();
                foreach (ISensor sensor in hardware.Sensors)
                {
                    bool power = sensor.SensorType == SensorType.Power;
                    if (power ? !cpu : sensor.SensorType != SensorType.Temperature) continue;
                    string name = sensor.Name;
                    if (string.IsNullOrEmpty(name) || name.Length > 64) continue;
                    if (cpu)
                    {
                        if (!(power ? PackagePower : CpuTemperature).IsMatch(name)) continue;
                    }
                    else if (!name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase)) continue;

                    string id = sensor.Identifier.ToString().ToLowerInvariant();
                    if (!id.StartsWith(device + (power ? "/power/" : "/temperature/"), StringComparison.Ordinal)
                        || !Reading.IsMatch(id.Substring(device.Length))) continue;
                    float? value = sensor.Value;
                    output.Append(id).Append('\t').Append(name).Append('\t');
                    if (value.HasValue && value.Value > 0 && value.Value < (power ? 2000 : 150))
                        output.Append(value.Value.ToString("R", CultureInfo.InvariantCulture));
                    output.Append('\n');
                    if (!cpu) coreListed = true;
                }
            }
            catch (Exception)
            {
                // An unavailable adapter must not suppress other devices or
                // cause an old sensor value to be sent as a new observation.
            }
            // Include even an adapter without a core sensor for disambiguation.
            // The empty field explicitly denotes unavailable data.
            if (!cpu && !coreListed) output.Append(device).Append("/temperature/0\tGPU Core\t\n");
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                computer.Close();
            }
        }
    }
}
