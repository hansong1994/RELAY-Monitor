using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Threading;

namespace Relay
{
    // Use the configured local sensor log for LHM 0.9.6. Older providers may
    // also supply board and fan sensors through the WMI Sensor class.
    internal sealed class Sensors : IDisposable
    {
        readonly object gate = new object();
        readonly Stopwatch clock = Stopwatch.StartNew();
        long nextCheck, acquired;
        bool busy, disposed;
        SensorLog snapshot;
        internal readonly SensorClient Client=new SensorClient();

        public void Read(Dictionary<string, double> values, Dictionary<string, string> info)
        {
            lock (gate)
            {
                if (disposed) return;
                SensorLog linked=Client.Current;
                if(linked!=null){Apply(linked,values,info);return;}
                long now = clock.ElapsedMilliseconds;
                bool fresh = snapshot != null && now - acquired < 8000 &&
                             (now - acquired) / 1000d + snapshot.AgeSeconds <= 10;
                if (fresh) Apply(snapshot, values, info);
                else
                {
                    info["sensors"] = snapshot == null ? "检测中" : "等待更新";
                    info["sensorStatus"] = snapshot == null ? "正在检测可用的温度传感器" : "测温数据已过期，正在等待新记录";
                }
                if (!busy && now >= nextCheck) busy = ThreadPool.QueueUserWorkItem(Probe);
            }
        }

        static void Apply(SensorLog sample, Dictionary<string,double> values, Dictionary<string,string> info)
        {
            info["sensors"] = sample.Provider.Length > 0 ? sample.Provider : sample.ShortStatus;
            foreach (var entry in sample.Board) values[entry.Key] = entry.Value;
            string status = sample.Status;
            if (!double.IsNaN(sample.Temperature))
            {
                values["cpuTemp"] = sample.Temperature;
                info["cpuTempSource"] = sample.Provider + " · " + sample.TemperatureName;
                status = "CPU 温度来自 " + sample.TemperatureName;
            }
            if (!double.IsNaN(sample.Power)) values["cpuPower"] = sample.Power;
            if (sample.Provider.Length > 0)
            {
                string gpu = sample.ApplyGpu(values, info);
                if (gpu.Length > 0) status += (status.Length > 0 ? "，" : "") + gpu;
            }
            info["sensorStatus"] = status;
        }
        static bool IsRunning(string processName)
        {
            var matches = Process.GetProcessesByName(processName);
            foreach (var process in matches) process.Dispose();
            return matches.Length != 0;
        }

        void Probe(object state)
        {
            SensorLog result = null;
            long started = clock.ElapsedMilliseconds;
            try
            {
                result = CpuReader.Inspect();
                foreach (string name in new[] { "LibreHardwareMonitor", "OpenHardwareMonitor" })
                {
                    lock (gate) { if (disposed) return; }
                    try
                    {
                        if (name == "LibreHardwareMonitor")
                        {
                            // Inspect() has already checked both LHM process names.
                            if (result.ShortStatus == "未启动" || System.IO.File.Exists(CpuReader.ProgramPath)) continue;
                        }
                        else if (!IsRunning(name)) continue;
                        var readings = Query(name);
                        if (!readings.HasData) continue;
                        if (double.IsNaN(result.Temperature) && (!double.IsNaN(readings.Temperature) || !result.HasData))
                            result = readings;
                        else foreach(var pair in readings.Board) result.Board[pair.Key] = pair.Value;
                        if (!double.IsNaN(result.Temperature)) break;
                    }
                    catch (ManagementException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Runtime.InteropServices.COMException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                }
            }
            catch (Exception ex) { Trace.WriteLine(ex.Message); }
            finally
            {
                lock (gate)
                {
                    busy = false;
                    snapshot = disposed ? null : result ?? SensorLog.Unavailable("读取失败","无法读取传感器，正在重试");
                    acquired = started;
                    nextCheck = started + (result != null && result.HasData ? 1800 : 3000);
                }
            }
        }

        static SensorLog Query(string provider)
        {
            var sample = new SensorLog { Provider = provider=="LibreHardwareMonitor" ? "LHM · WMI" : "OHM · WMI",
                                         Status = "硬件监视器未提供有效 CPU 温度" };
            var ranks = new Dictionary<string, int>();
            var timeout = TimeSpan.FromSeconds(2);
            var scope = new ManagementScope(@"\\.\root\" + provider, new ConnectionOptions { Timeout = timeout });
            var query = new ObjectQuery("SELECT * FROM Sensor WHERE SensorType='Temperature' " +
                                        "OR SensorType='Power' OR SensorType='Fan'");
            var options = new EnumerationOptions { Timeout = timeout, ReturnImmediately = true, Rewindable = false };
            using (var search = new ManagementObjectSearcher(scope, query, options))
            using (var rows = search.Get())
            {
                foreach (ManagementObject row in rows)
                using (row)
                {
                    object raw = row["Value"];
                    if (raw == null || raw == DBNull.Value) continue;
                    string parent = Convert.ToString(row["Parent"]);
                    string kind = Convert.ToString(row["SensorType"]);
                    string name = Convert.ToString(row["Name"]);
                    double value = Convert.ToDouble(raw);
                    string[] id = parent.Trim('/').ToLowerInvariant().Split('/');
                    if (id.Length == 2) sample.Consider(id[0], id[1], kind.ToLowerInvariant(), name, value);
                    if (id[0] == "lpc" || id[0] == "motherboard" || id[0] == "ec" || id[0] == "embeddedcontroller")
                        BoardReading(sample.Board, ranks, kind, name, value);
                }
            }
            return sample;
        }

        static void BoardReading(Dictionary<string, double> values, Dictionary<string, int> ranks,
                                 string kind, string label, double value)
        {
            if (!(value > 0) || double.IsInfinity(value)) return;
            string name = label.Trim().ToLowerInvariant().Replace(" ", "").Replace("#", "").Replace("_", "");
            string key = null;
            int rank = 1;
            if (kind == "Temperature" && value < 150)
            {
                if (name == "motherboard" || name == "mainboard" || name == "mb" || name == "主板")
                {
                    key = "boardTemp";
                    rank = 2;
                }
                else if (name == "system" || name == "system1") key = "boardTemp";
            }
            else if (kind == "Fan" && value <= 30000 &&
                     (name == "cpufan" || name == "cpufan1" || name == "cpu" || name == "cpu风扇"))
                key = "cpuFan";
            if (key == null) return;
            int previous;
            if (ranks.TryGetValue(key, out previous) && previous >= rank) return;
            ranks[key] = rank;
            values[key] = value;
        }
        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                Client.Dispose();
                snapshot = null;
            }
        }
    }
}
