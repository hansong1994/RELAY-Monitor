using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Relay
{
    internal sealed class PeripheralBattery
    {
        internal readonly string Key, Name, Kind, Source;
        internal readonly int Percent;
        internal readonly bool? Charging;
        internal bool Valid { get { return Percent>=0 && Percent<=100; } }
        // A cable-connected tablet is present even when it reports no charge.
        internal bool Wired { get { return Kind=="tablet" && Source=="USB" && !Valid; } }
        internal bool Visible { get { return Valid || Wired; } }
        internal string Readout { get { return Valid?Percent+"%":"—"; } }
        internal string Label
        {
            get
            {
                switch(Kind)
                {
                    case "headset":return "耳机";
                    case "mouse":return "鼠标";
                    case "keyboard":return "键盘";
                    case "tablet":return "数位板";
                    case "gamepad":return "手柄";
                    case "phone":return "手机";
                    default:return "外设";
                }
            }
        }
        internal string ShortName
        {
            get
            {
                string label=Name.StartsWith("ROG ",StringComparison.OrdinalIgnoreCase)?Name.Substring(4):Name;
                if(label=="OMNI RECEIVER")return "OMNI";
                if(label=="Intuos Pro M" || label=="Wacom Intuos Pro M")return "Intuos Pro M";
                return label.Length<=15?label:label.Substring(0,char.IsHighSurrogate(label[13])?13:14)+"…";
            }
        }
        internal string State
        {
            get
            {
                return Wired?"有线连接":!Valid?"暂无读数":Charging==true?"充电中":Percent==100?"电量已满":
                    Percent<=20?"低电量":Charging==false?"使用电池":"已连接";
            }
        }
        internal PeripheralBattery(string key,string name,string kind,int percent,bool? charging,string source)
        {
            Key=key;
            Name=new string((name??"").Where(c=>!char.IsControl(c)).Take(90).ToArray()).Trim();
            Kind=kind; Source=source;
            Percent=percent>=0 && percent<=100?percent:-1;
            Charging=Valid?charging:null;
        }
    }

    internal static class PeripheralReader
    {
        const string Delta="vid_0b05&pid_1afa&mi_03&col04";
        const string Omni="vid_0b05&pid_1ace&mi_02&col03";

        static string LocalKey(string path)
        {
            using(var sha=SHA256.Create())
                return "usb-"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant())),0,8).Replace("-","");
        }

        internal static bool ParseStatus(bool headset,byte[] response,byte[] charge,out int level,out bool? charging)
        {
            level=-1;charging=null;
            byte id=headset?(byte)0xcc:(byte)3;
            if(!Reply(response,id,7))return false;
            int n=response[headset?6:5];
            // The mouse receiver uses zero when the mouse has gone to sleep.
            if(n>100 || (!headset && n==0))return false;
            level=n;
            if(!headset)charging=response[10]!=0;
            else if(Reply(charge,id,8) && charge[5]<=1)charging=charge[5]==1;
            return true;
        }

        static bool Reply(byte[] b,byte id,byte op)
        {
            return b!=null && b.Length==64 && b[0]==id && b[1]==0x12 && b[2]==op &&
                !(b[5]==0xff && b[6]==0xaa);
        }

        static PeripheralBattery ReadRog(string path,bool headset)
        {
            string name=headset?"ROG DELTA II":"ROG OMNI RECEIVER";
            string kind=headset?"headset":"mouse";
            int level=-1;
            bool? charging=null;
            // New shared handle per sample, so stale replies do not span polls.
            using(var h=PeripheralHid.Open(path,0xc0000000))
            {
                bool input=false,output=false;
                byte id=headset?(byte)0xcc:(byte)3;
                var caps=PeripheralHid.Inspect(h,delegate(int type,bool button,byte[] data,int i){
                    if(data[i+2]==id) { input|=type==0;output|=type==1; }
                });
                if(input && output && caps[0]==1 && caps[1]==(headset?0xff00:0xff01) && caps[2]==64 && caps[3]==64)
                {
                    byte[] response=PeripheralHid.Query(h,id,7);
                    byte[] power=headset && response!=null ? PeripheralHid.Query(h,id,8) : null;
                    ParseStatus(headset,response,power,out level,out charging);
                }
            }
            return new PeripheralBattery(LocalKey(path),name,kind,level,charging,"ROG 2.4 GHz");
        }

        internal static List<PeripheralBattery> Read()
        {
            var found=new List<PeripheralBattery>();
            try
            {
                foreach(string path in PeripheralHid.Paths())
                {
                    var parts=path.Split('#');
                    if(parts.Length<3)continue;
                    var part=parts[1].ToLowerInvariant();
                    try
                    {
                        if(part==Delta||part==Omni)found.Add(ReadRog(path,part==Delta));
                        else if(part=="vid_056a&pid_0357&mi_00&col02")
                            found.Add(new PeripheralBattery(LocalKey(path),"Wacom Intuos Pro M","tablet",-1,null,"USB"));
                    }
                    catch(Exception) { /* An unplug during one query must not affect the rest. */ }
                }
            }
            catch(Exception) { }
            try { PeripheralBluetooth.Read(found); } catch(Exception) { }
            return found.GroupBy(b=>b.Key).Select(g=>g.First()).OrderBy(b=>b.Kind).ThenBy(b=>b.Key).ToList();
        }
    }
}
