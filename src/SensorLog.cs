using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Relay
{
    // One immutable-after-publication pass over the LHM sensor table. Keep GPU
    // candidates separate until the sampler can identify its selected adapter.
    internal sealed class SensorLog
    {
        internal string Provider="", Status="", ShortStatus="等待数据";
        internal double Temperature=double.NaN, Power=double.NaN;
        internal string TemperatureName="";
        internal double AgeSeconds;
        internal readonly Dictionary<string,double> Board=new Dictionary<string,double>();
        int rank, coreCount;
        double coreSum;
        sealed class GpuSensor
        {
            internal string Device, Type;
            internal bool Ambiguous, HasCore;
            internal double Temperature=double.NaN;
        }
        readonly Dictionary<string,GpuSensor> graphics=new Dictionary<string,GpuSensor>(StringComparer.OrdinalIgnoreCase);
        internal bool HasData { get { return !double.IsNaN(Temperature)||!double.IsNaN(Power)||Board.Count>0||graphics.Count>0; } }
        internal static SensorLog Unavailable(string state,string reason){
            return new SensorLog{ShortStatus=state,Status=reason};
        }
        static bool Number(string value){
            if(value.Length==0 || value.Length>10)return false;
            foreach(char c in value)if(c<'0'||c>'9')return false;
            return true;
        }
        static bool CoreName(string name){
            foreach(string stem in new[]{"p-core#","e-core#","cpucore#","core#"})
                if(name.StartsWith(stem,StringComparison.Ordinal))return Number(name.Substring(stem.Length));
            return false;
        }
        internal void Consider(string device,string index,string type,string label,double value){
            if(device.StartsWith("gpu-",StringComparison.Ordinal)){
                Graphics(device,index,type,label,value);
                return;
            }
            if(index!="0" || !(value>0) || label.Length>80 ||
               (device!="intelcpu" && device!="amdcpu" && device!="genericcpu" && device!="cpu"))return;
            string name=label.Trim().Replace(" ","").ToLowerInvariant();
            if(type=="power" && value<2000 && (name=="package"||name=="cpupackage"||name=="cpupackagepower"))
                Power=value;
            if(type!="temperature" || value>=150)return;
            int candidate=0;
            bool amd=device=="amdcpu";
            switch(name){
                case "core(tctl/tdie)":case "cpu(tctl/tdie)":if(amd)candidate=9;break;
                case "core(tdie)":case "cpu(tdie)":if(amd)candidate=8;break;
                case "cpupackage":case "package":candidate=7;break;
                case "coreaverage":case "core(average)":case "cpucores":candidate=6;break;
                case "coremax":candidate=5;break;
                case "cpu(tctl)":case "core(tctl)":if(amd)candidate=4;break;
                case "cpucore":case "cpu":candidate=3;break;
                default:
                    if(!CoreName(name))return;
                    coreSum+=value;coreCount++;
                    if(rank<=1){rank=1;Temperature=coreSum/coreCount;TemperatureName="已读核心均温";}
                    return;
            }
            if(candidate<=rank)return;
            rank=candidate;
            Temperature=value;
            TemperatureName=label.Trim();
        }
        void Graphics(string device,string index,string type,string label,double value){
            string vendor;
            switch(device){
                case "gpu-amd":vendor="AMD";break;
                case "gpu-nvidia":vendor="NVIDIA";break;
                case "gpu-intel":case "gpu-intel-integrated":vendor="Intel";break;
                default:return;
            }
            if(!Number(index) && !(device=="gpu-intel" && index.StartsWith("0x",StringComparison.Ordinal) &&
                index.Length==6 && Array.TrueForAll(index.Substring(2).ToCharArray(),Uri.IsHexDigit)))return;
            GpuSensor entry;
            string id=device+"/"+index;
            if(!graphics.TryGetValue(vendor,out entry)){
                entry=new GpuSensor{Type=device,Device=id};graphics.Add(vendor,entry);
            }else if(entry.Device!=id)entry.Ambiguous=true;
            // GPU Memory, Hot Spot, SoC, ACPI and CPU Package are not a core sensor.
            if(type!="temperature" || !label.Trim().Equals("GPU Core",StringComparison.OrdinalIgnoreCase))return;
            if(entry.HasCore)entry.Ambiguous=true;
            entry.HasCore=true;
            if(value>0 && value<150)entry.Temperature=value;
        }
        internal string ApplyGpu(Dictionary<string,double> values,Dictionary<string,string> info){
            double current;
            if(values.TryGetValue("gpuTemp",out current) && current>0 && current<200)return "";
            string vendor,adapter,count,kind;
            if(!info.TryGetValue("gpuVendor",out vendor) || string.IsNullOrEmpty(vendor) ||
               !info.TryGetValue("gpu",out adapter) || string.IsNullOrWhiteSpace(adapter))return "";
            info.TryGetValue("gpuKind",out kind);
            GpuSensor entry;
            if(!graphics.TryGetValue(vendor,out entry))
                return graphics.Count==0 && Provider=="LHM · CSV"?"当前日志未包含 GPU 传感器":"无匹配的 GPU 测温数据";
            if(entry.Ambiguous || !info.TryGetValue("gpuVendorCount",out count) || count!="1")
                return "无法唯一匹配同厂显卡，未使用组件温度";
            if((entry.Type=="gpu-intel-integrated" && kind!="核显") || (entry.Type=="gpu-intel" && kind!="独显"))
                return "Intel 显卡类型不匹配，未使用组件温度";
            if(double.IsNaN(entry.Temperature))
                return kind=="核显"?"核显未提供独立核心温度":"显卡未提供有效 GPU Core 温度";
            values["gpuTemp"]=entry.Temperature;
            info["gpuTempSource"]=Provider+" · GPU Core";
            return "GPU 核心温度已读取";
        }
        // Limit each line even when a damaged file has no newline. LHM writes
        // invariant CSV, with quoted sensor labels and numeric readings only.
        static string Header(StreamReader input){
            var text=new StringBuilder();
            int c;
            while((c=input.Read())>=0 && c!='\n'){
                if(text.Length>=65536)throw new InvalidDataException();
                if(c!='\r')text.Append((char)c);
            }
            return text.ToString();
        }
        internal static SensorLog Load(string path){
            try{return ReadCsv(path);}
            catch(UnauthorizedAccessException){return Unavailable("权限不足","无法读取测温日志，请检查文件权限");}
            catch(InvalidDataException){return Unavailable("格式异常","测温日志格式异常，请检查记录文件");}
            catch(IOException){return Unavailable("等待日志","暂时无法读取测温日志，正在重试");}
        }
        static SensorLog ReadCsv(string path){
            var file=new FileInfo(path);
            if(!file.Exists || (file.Attributes&FileAttributes.ReparsePoint)!=0)
                return Unavailable("等待日志","未发现测温日志，请确认已启用传感器记录");
            double age=(DateTime.UtcNow-file.LastWriteTimeUtc).TotalSeconds;
            if(age < -2 || age>10)return Unavailable("数据过期","测温日志时间异常或已超过 10 秒未更新");
            string ids,labels,row;
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                using(var reader=new StreamReader(stream,Encoding.UTF8,true,4096,true)){
                    ids=Header(reader);labels=Header(reader);
                }
                if(ids.Length==0 || labels.Length==0)return Unavailable("等待日志","正在等待测温组件写入日志");
                int take=(int)Math.Min(32768L,stream.Length);
                stream.Seek(-take,SeekOrigin.End);
                byte[] bytes=new byte[take];
                int n=0,read;
                while(n<bytes.Length && (read=stream.Read(bytes,n,bytes.Length-n))>0)n+=read;
                string tail=Encoding.UTF8.GetString(bytes,0,n);
                int end=tail.LastIndexOf('\n');
                int begin=end>0?tail.LastIndexOf('\n',end-1)+1:0;
                if(begin==0)return Unavailable("等待日志","等待完整的测温记录");
                row=tail.Substring(begin,end-begin).TrimEnd('\r');
            }
            if(!ids.StartsWith(",",StringComparison.Ordinal) || !labels.StartsWith("Time,\"",StringComparison.Ordinal) ||
               !labels.EndsWith("\"",StringComparison.Ordinal) || labels.Length<7)throw new InvalidDataException();
            if(row==labels)return Unavailable("等待日志","等待首条测温记录");
            string[] keys=ids.Split(','), values=row.Split(',');
            string[] names=labels.Substring(6,labels.Length-7).Split(new[]{"\",\""},StringSplitOptions.None);
            if(keys.Length!=names.Length+1 || values.Length!=keys.Length || keys.Length>4096)
                throw new InvalidDataException();
            DateTime measured;
            if(!DateTime.TryParseExact(values[0],"G",CultureInfo.InvariantCulture,DateTimeStyles.None,out measured))
                throw new InvalidDataException();
            age=(DateTime.Now-measured).TotalSeconds;
            if(age < -2 || age>10)return Unavailable("数据过期","最近一条测温记录已过期或时间异常");
            var result=new SensorLog{Provider="LHM · CSV",AgeSeconds=Math.Max(0,age)};
            for(int i=1;i<keys.Length;i++){
                if(!keys[i].StartsWith("/",StringComparison.Ordinal))continue;
                string[] id=keys[i].Substring(1).ToLowerInvariant().Split('/');
                if(id.Length!=4 || !Number(id[3]))continue;
                if(!id[0].StartsWith("gpu-",StringComparison.Ordinal) && id[2]!="temperature" && id[2]!="power")continue;
                double value;
                if(!double.TryParse(values[i],NumberStyles.Float,CultureInfo.InvariantCulture,out value))value=double.NaN;
                result.Consider(id[0],id[1],id[2],names[i-1],value);
            }
            if(double.IsNaN(result.Temperature))
                result.Status="日志未提供有效 CPU 温度，请检查硬件支持与组件权限";
            return result;
        }
    }
}
