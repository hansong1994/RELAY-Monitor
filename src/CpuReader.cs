using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Web.Script.Serialization;

namespace Relay
{
    // LibreHardwareMonitor 0.9.5+ no longer publishes WMI. Prefer the local
    // local CPU/GPU log. The managed installation never needs a web server.
    // Use from the optional sensor worker, never from the UI or main sampler.
    internal static class CpuReader
    {
        const string Endpoint = "http://127.0.0.1:8085/data.json";
        const int MaxBytes = 2 * 1024 * 1024;
        internal static string LogDirectory { get { return Path.Combine(Prefs.Folder,"LibreHardwareMonitor-0.9.6"); } }
        internal static string ProgramPath { get { return Path.Combine(LogDirectory,"LibreHardwareMonitor.exe"); } }
        static readonly Lazy<HttpClient> Client = new Lazy<HttpClient>(delegate
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false, UseDefaultCredentials = false,
                UseCookies = false, UseProxy = false
            };
            return new HttpClient(handler)
            {
                Timeout = TimeSpan.FromMilliseconds(1250),
                MaxResponseContentBufferSize = MaxBytes
            };
        });

        static bool Running(string name)
        {
            Process[] matches = Process.GetProcessesByName(name);
            foreach (Process p in matches) p.Dispose();
            return matches.Length != 0;
        }

        public static bool TryRead(out double temp, out string source)
        {
            double power;
            return TryRead(out temp, out source, out power) && !double.IsNaN(temp);
        }

        public static bool TryRead(out double temp, out string source, out double power)
        {
            var log = Inspect();
            temp = log.Temperature;
            power = log.Power;
            source = null;
            if (double.IsNaN(temp) && double.IsNaN(power)) return false;
            source = log.Provider.Replace("LHM ·", "LibreHardwareMonitor ·");
            return true;
        }

        // LHM 0.9.6 supports daily and per-session CSV files. Only inspect
        // today's newest matching file. Never combine different sessions.
        internal static SensorLog Inspect()
        {
            try
            {
                if (!Running("LibreHardwareMonitor") && !Running("LibreHardwareMonitor.Windows.Forms"))
                    return SensorLog.Unavailable("未启动", "测温组件未启动，启动后可读取受支持的传感器");
                if (Directory.Exists(LogDirectory))
                {
                    string prefix = "LibreHardwareMonitorLog-" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    FileInfo latest = null;
                    foreach (var file in new DirectoryInfo(LogDirectory).EnumerateFiles(prefix+"*.csv"))
                    {
                        if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        string name = Path.GetFileNameWithoutExtension(file.Name);
                        uint session;
                        if (name != prefix && (!name.StartsWith(prefix+"-", StringComparison.Ordinal) ||
                            !uint.TryParse(name.Substring(prefix.Length+1), NumberStyles.None, CultureInfo.InvariantCulture, out session)))
                            continue;
                        if (latest == null || file.LastWriteTimeUtc > latest.LastWriteTimeUtc) latest = file;
                    }
                    if (latest == null)
                        return SensorLog.Unavailable("等待日志", "测温组件正在运行，尚未发现今天的传感器日志");
                    return SensorLog.Load(latest.FullName);
                }
                // Compatibility only for an existing external LHM installation.
                // The bundled configuration does not enable a web server.
                using (HttpResponseMessage response = Client.Value.GetAsync(Endpoint).GetAwaiter().GetResult())
                {
                    if (response.IsSuccessStatusCode && response.Content.Headers.ContentType != null &&
                        String.Equals(response.Content.Headers.ContentType.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
                    {
                        string text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        var reading = ReadHttp(text);
                        if (!double.IsNaN(reading.Temperature)) return reading;
                    }
                }
                return SensorLog.Unavailable("等待数据", "外部硬件监视器未返回有效 CPU 温度");
            }
            catch (UnauthorizedAccessException) { return SensorLog.Unavailable("权限不足", "没有测温日志的读取权限"); }
            catch (Exception) { return SensorLog.Unavailable("等待数据", "暂时无法读取测温数据，正在重试"); }
        }

        static bool ReadLog(string path, out double temp, out double power)
        {
            var log = SensorLog.Load(path);
            temp = log.Temperature;
            power = log.Power;
            return !double.IsNaN(temp) || !double.IsNaN(power);
        }
        static string Field(Dictionary<string, object> node, string name)
        {
            object value;
            return node.TryGetValue(name, out value) ? (value as string ?? "") : "";
        }

        static double Parse(string text)
        {
            return ReadHttp(text).Temperature;
        }

        static SensorLog ReadHttp(string text)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 40 };
            object root = json.DeserializeObject(text);
            var nodes = new Stack<object>();
            nodes.Push(root);
            var sample = new SensorLog { Provider="LHM · HTTP" };
            while (nodes.Count != 0)
            {
                var item = nodes.Pop() as Dictionary<string, object>;
                if (item == null) continue;
                object children;
                if (item.TryGetValue("Children", out children) && children is IList)
                    foreach (object child in (IList)children) nodes.Push(child);
                if (Field(item, "Type") != "Temperature") continue;
                string[] id = Field(item, "SensorId").Trim('/').ToLowerInvariant().Split('/');
                if (id.Length != 4 || id[1] != "0" || id[2] != "temperature") continue;
                if (id[0] != "amdcpu" && id[0] != "intelcpu" && id[0] != "genericcpu") continue;
                string value = Field(item, "Value").Trim();
                bool fahrenheit = value.EndsWith("°F", StringComparison.OrdinalIgnoreCase);
                if (!fahrenheit && !value.EndsWith("°C", StringComparison.OrdinalIgnoreCase)) continue;
                double number;
                if (!double.TryParse(value.Substring(0, value.Length - 2).Trim().Replace(',', '.'),
                                     NumberStyles.Float, CultureInfo.InvariantCulture, out number)) continue;
                if (fahrenheit) number = (number - 32) / 1.8;
                if (!(number > 0 && number < 150)) continue;
                sample.Consider(id[0],id[1],id[2],Field(item,"Text"),number);
            }
            return sample;
        }
    }
}
