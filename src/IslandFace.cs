using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Relay
{
    internal sealed class IslandReading
    {
        internal static readonly string[] Keys={"cpu","gpu","ram","battery","net","disk","system","weather","peripherals"};
        internal static readonly string[] Names={"处理器","图形处理器","内存","电池","网络","磁盘","系统","日期、时间和天气","外设电量"};
        internal static readonly string[] Descriptions={"温度与占用率","温度与占用率","已用 / 总容量与占用率","电量、供电状态与续航","下载与上传速度","最忙盘符与活动时间","运行时间与进程数","地名、天气与气温","逐台显示所选设备的电量"};
        const string DevicePrefix="peripherals:";
        internal readonly string Key,Label,Left,Small,Right,Unit;
        internal IslandReading(string key,string label,string left,string small,string right,string unit){
            Key=key;Label=label;Left=left;Small=small;Right=right;Unit=unit;
        }
        internal static List<string> Clean(List<string> requested){
            var result=(requested??new List<string>()).Where(x=>Array.IndexOf(Keys,x)>=0).Distinct().ToList();
            return result.Count==0?Keys.ToList():result;
        }
        // Only the category is saved. Runtime slots use stable device keys so a
        // reconnect or a different enumeration order cannot change the active item.
        internal static string Category(string key){
            return key!=null&&key.StartsWith(DevicePrefix,StringComparison.Ordinal)?"peripherals":key;
        }
        internal static string[] Available(Prefs p,IslandBattery battery,List<PeripheralBattery> devices=null){
            var cycle=new List<string>();
            foreach(var key in p.IslandItems){
                if(key=="peripherals"){
                    if(devices!=null)foreach(var device in devices)if(device.Visible)cycle.Add(DevicePrefix+device.Key);
                }else if(key!="battery"||battery.HasBattery)cycle.Add(key);
            }
            if(cycle.Count==0)cycle.Add(p.IslandItems.Contains("peripherals")?"peripherals":"battery");
            return cycle.ToArray();
        }
        static string Value(Sample s,string key,string format="0"){
            double value=Metric.Value(s.Values,key);
            if(double.IsNaN(value)||value<0)return Metric.Index[key].Missing;
            return value.ToString(format,CultureInfo.InvariantCulture);
        }
        static string Speed(Sample s,string key,out string unit){
            double value=Metric.Value(s.Values,key);
            int i=0;
            if(double.IsNaN(value)||value<0){unit="";return "—";}
            while(value>=1024&&i<4){i++;value/=1024;}
            unit=new[]{"B/s","KiB/s","MiB/s","GiB/s","TiB/s"}[i];
            return value.ToString(i==0||value>=100?"0":"0.#",CultureInfo.InvariantCulture);
        }
        internal static IslandReading From(string key,Sample s,IslandBattery battery,bool paused,bool stale,List<PeripheralBattery> devices=null){
            if(paused)return new IslandReading("paused","RELAY","已暂停","","Ⅱ","");
            if(Category(key)=="peripherals"){
                var device=devices==null?null:devices.FirstOrDefault(d=>d.Visible&&DevicePrefix+d.Key==key);
                if(device==null)return new IslandReading("peripherals","外设","暂无读数","","—","");
                string name=device.ShortName;
                if(device.Wired)return new IslandReading(key,device.Label,name,"有线","—","");
                string status=device.Charging==true?"充电中":device.Percent<=20?"低电量":"";
                return new IslandReading(key,device.Label,string.IsNullOrEmpty(name)?"已连接":name,status,
                    device.Percent.ToString(CultureInfo.InvariantCulture),"%");
            }
            if(key=="weather"){
                var now=DateTime.Now;
                var weather=Weather.ShortText;
                return new IslandReading(key,now.ToString("yyyy.MM.dd",CultureInfo.InvariantCulture),
                    now.ToString("HH:mm",CultureInfo.InvariantCulture),(Weather.City??"").Trim(),
                    string.IsNullOrWhiteSpace(weather)?"天气未设置":weather.Trim(),"");
            }
            if(key=="battery"){
                string state=battery.Status;
                if(!battery.HasBattery)return new IslandReading(key,"",state,"","—","");
                var remaining=battery.Minutes<0?"":battery.Minutes==0?"不足 1 分钟":
                    battery.Minutes<60?"约 "+battery.Minutes+" 分钟":
                    "约 "+(battery.Minutes/60)+" 小时 "+(battery.Minutes%60)+" 分";
                return new IslandReading(key,"",state,remaining,battery.Percent>=0?battery.Percent.ToString():"—","%");
            }
            if(stale&&key!="disk")return new IslandReading(key,key.ToUpperInvariant(),"采样中断","","—","");
            switch(key){
                case "cpu": case "gpu":
                    var temp=Value(s,key+"Temp");
                    return new IslandReading(key,key.ToUpperInvariant(),temp,temp=="NA"?"":"°C",Value(s,key),"%");
                case "ram":
                    return new IslandReading(key,"RAM",Value(s,"ramUsed","0.#"),"/ "+Value(s,"ramTotal","0.#")+" GiB",Value(s,"ram"),"%");
                case "disk":
                    string drive;
                    if(!s.Info.TryGetValue("busyDrive",out drive)||string.IsNullOrEmpty(drive))drive="—";
                    return new IslandReading(key,"DISK",drive,"活动时间",Value(s,"busyDisk","0.#"),"%");
                case "net":
                    string downUnit,upUnit;
                    string down=Speed(s,"down",out downUnit),up=Speed(s,"up",out upUnit);
                    return new IslandReading(key,"↓",down,downUnit,"↑ "+up,upUnit);
                default:
                    double t=Metric.Value(s.Values,"uptime");
                    string time="—",unit="";
                    if(!double.IsNaN(t)&&t>=0&&t<TimeSpan.MaxValue.TotalSeconds){
                        var span=TimeSpan.FromSeconds(t);
                        time=(span.Days>0?span.Days+"d ":"")+span.ToString(@"hh\:mm");
                        unit="运行时长";
                    }
                    return new IslandReading("system","",time,unit,Value(s,"processes"),"进程");
            }
        }
    }

    // Only the current readout is visible, clipped to the capsule as it slides in.
    // The optical layer never transforms the text, lightning badge or ring.
    internal sealed class IslandFace : Grid
    {
        internal const int W=352,H=40;
        static readonly Brush Gold=Paint("#F0ED37");
        static Brush Paint(string hex){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;}
        static readonly string[] Glyphs={
            "M4,4H16V16H4Z M7,7V13H13V7Z M5,1H7V4H5Z M9,1H11V4H9Z M13,1H15V4H13Z M5,16H7V19H5Z M9,16H11V19H9Z M13,16H15V19H13Z M1,5H4V7H1Z M1,9H4V11H1Z M1,13H4V15H1Z M16,5H19V7H16Z M16,9H19V11H16Z M16,13H19V15H16Z",
            "M1,4H19V15H1Z M10,9.5A3.5,3.5 0 1 0 3,9.5A3.5,3.5 0 1 0 10,9.5 M12,7H17V8.5H12Z M12,10H17V11.5H12Z M4,15H13V17H4Z",
            "M1,4H19V14H1Z M3,6H6V12H3Z M8.5,6H11.5V12H8.5Z M14,6H17V12H14Z M2,15H6V17H2Z M7,15H11V17H7Z M13,15H18V17H13Z",
            "M2,5H18V17H2Z M4,2H8V5H4Z M12,2H16V5H12Z M10,6L6,12H9L8,16L14,9H11L12,6Z",
            "M5,2L10,7H7V15H4V7H1Z M13,5H16V13H19L14.5,18L10,13H13Z",
            "M4,3H16L19,12H1Z M1,13H19V17H1Z M4,14H6V16H4Z M8,14H10V16H8Z",
            "M1,3H19V15H1Z M3,5V13H17V5Z M8,15H12V17H15V18H5V17H8Z",
            "M4.8,17A4.1,4.1 0 0 1 4.35,8.82A5.35,5.35 0 0 1 14.7,9A4,4 0 0 1 15.3,17Z M4.8,15.2H15.3A2.2,2.2 0 0 0 15.3,10.8H13.15A3.62,3.62 0 0 0 5.93,10.6H4.8A2.3,2.3 0 0 0 4.8,15.2Z M13.65,5.6L15.2,2.65L16.7,3.5L15.05,6.48Z M16.2,7.15L19,5.5L19.8,7L16.94,8.5Z",
            "M1,5H16V15H1Z M3,7V13H14V7Z M17,8H19V12H17Z M4,8H6V12H4Z M7,8H9V12H7Z M10,8H12V12H10Z",
            "M5,3H8V17H5Z M12,3H15V17H12Z"
        };
        internal static FrameworkElement Icon(string key,Brush color){
            int i=Array.IndexOf(IslandReading.Keys,IslandReading.Category(key));
            var canvas=new Canvas{Width=20,Height=20};
            canvas.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(Glyphs[i<0?Glyphs.Length-1:i]),Fill=color});
            return canvas;
        }
        readonly Border ring;
        readonly Border portrait=new Border{Width=30,Height=30,CornerRadius=new CornerRadius(15)};
        internal void SetAvatar(ImageBrush brush){
            if(portrait.Background!=brush)portrait.Background=brush;
        }
        readonly IslandType content;
        readonly TranslateTransform motion=new TranslateTransform();
        internal readonly IslandMaterial Surface=new IslandMaterial();
        string key;
        internal IslandFace(){
            Width=W;Height=H;UseLayoutRounding=false;
            Children.Add(Surface);
            RenderOptions.SetBitmapScalingMode(portrait,BitmapScalingMode.HighQuality);
            Children.Add(new Border{Width=33,Height=33,Margin=new Thickness(4,0,0,0),
                HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(17),
                BorderThickness=new Thickness(1),BorderBrush=Paint("#C7F7F5E9"),
                Background=Paint("#AC5D6063"),Child=portrait});
            var mask=new Grid{ClipToBounds=true,Margin=new Thickness(47,0,44,0)};
            content=new IslandType{RenderTransform=motion};
            mask.Children.Add(content);Children.Add(mask);
            ring=new Border{Width=33,Height=33,BorderThickness=new Thickness(2.9),BorderBrush=Gold,Background=Paint("#85212325"),CornerRadius=new CornerRadius(18),
                Margin=new Thickness(0,0,4,0),HorizontalAlignment=HorizontalAlignment.Right};
            Children.Add(ring);
        }
        internal void Display(IslandReading r,bool animate){
            bool swap=key!=r.Key;
            bool roll=animate&&key!=null&&swap&&IsVisible&&SystemParameters.ClientAreaAnimation;
            if(swap){key=r.Key;ring.Child=Icon(key,Gold);}
            content.Update(r);
            AutomationProperties.SetName(this,(r.Label+" "+r.Left+" "+r.Small+" "+r.Right+" "+r.Unit).Trim());
            if(roll){
                var ease=new QuadraticEase{EasingMode=EasingMode.EaseOut};
                motion.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(25,0,TimeSpan.FromMilliseconds(205)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
                content.BeginAnimation(OpacityProperty,new DoubleAnimation(.12,1,TimeSpan.FromMilliseconds(165)){FillBehavior=FillBehavior.Stop});
            }
        }
    }
}
