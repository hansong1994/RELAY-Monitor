using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Relay
{
    internal sealed class Metric
    {
        internal string Key, Name, Short, Unit;
        internal int Group;
        internal Metric(int g, string key, string name, string label, string unit = "")
        { Group = g; Key = key; Name = name; Short = label; Unit = unit; }

        internal static string[] Groups = {"处理器","图形处理器","物理内存","网络流量","磁盘存储","系统状态"};
        internal static string[] Codes = {"CPU","GPU","RAM","NET","DISK","SYS"};
        internal static string[] Symbols = {"\uE950","\uE7F8","\uEEA0","\uE774","\uEDA2","\uE9D9"};
        internal static Metric[] All = {
            new Metric(0,"cpu","CPU 占用率","CPU","%"),
            new Metric(0,"freq","当前频率","频率","GHz"),
            new Metric(0,"logical","逻辑处理器","线程"),
            new Metric(0,"cpuTemp","CPU 温度","CPU温","°C"),
            new Metric(0,"cpuPower","CPU 功耗","CPU W","W"),
            new Metric(0,"cpuFan","CPU 风扇","风扇","RPM"),
            new Metric(1,"gpu","GPU 占用率","GPU","%"),
            new Metric(1,"gpuTemp","GPU 温度","GPU温","°C"),
            new Metric(1,"gpuPower","GPU 功耗","功耗","W"),
            new Metric(1,"vram","显存占用率","显存","%"),
            new Metric(1,"vramUsed","已用显存","显存用","GiB"),
            new Metric(1,"vramTotal","显存总量","显存总","GiB"),
            new Metric(1,"vramFree","可用显存","显存余","GiB"),
            new Metric(1,"gpuShared","已用共享显存","共享","GiB"),
            new Metric(1,"gpuClock","核心频率","核心","MHz"),
            new Metric(1,"gpuMemClock","显存频率","显频","MHz"),
            new Metric(1,"gpuFan","GPU 风扇","GPU扇","%"),
            new Metric(1,"gpuMemLoad","显存读写负载","读写","%"),
            new Metric(1,"gpuEncode","视频编码","编码","%"),
            new Metric(1,"gpuDecode","视频解码","解码","%"),
            new Metric(2,"ram","内存占用率","RAM","%"),
            new Metric(2,"ramUsed","已用内存","已用","GiB"),
            new Metric(2,"ramFree","可用内存","可用","GiB"),
            new Metric(2,"ramTotal","内存总量","总量","GiB"),
            new Metric(2,"cache","系统缓存","缓存","GiB"),
            new Metric(2,"commit","提交率","提交","%"),
            new Metric(2,"commitUsed","已提交","已提交","GiB"),
            new Metric(2,"commitLimit","提交上限","上限","GiB"),
            new Metric(3,"down","下载速度","↓","B/s"),
            new Metric(3,"up","上传速度","↑","B/s"),
            new Metric(3,"rx","累计接收","收","B"),
            new Metric(3,"tx","累计发送","发","B"),
            new Metric(3,"link","链路速度","链路","Mbps"),
            new Metric(3,"rxPackets","接收数据包","收包"),
            new Metric(3,"txPackets","发送数据包","发包"),
            new Metric(4,"read","读取速度","读","B/s"),
            new Metric(4,"write","写入速度","写","B/s"),
            new Metric(4,"busyDisk","最忙磁盘活动时间","DISK","%"),
            new Metric(4,"active","磁盘活动时间","盘均","%"),
            new Metric(4,"disk","系统盘使用率","系统盘","%"),
            new Metric(4,"diskFree","系统盘可用","盘余","GiB"),
            new Metric(4,"diskUsed","系统盘已用","盘用","GiB"),
            new Metric(4,"diskTotal","系统盘总量","盘总","GiB"),
            new Metric(4,"queue","磁盘队列","队列"),
            new Metric(4,"iops","每秒读写次数","IOPS"),
            new Metric(5,"uptime","运行时间","运行","s"),
            new Metric(5,"processes","进程数","进程"),
            new Metric(5,"threads","线程数","线程数"),
            new Metric(5,"handles","句柄数","句柄"),
            new Metric(5,"boardTemp","主板温度","主板","°C"),
            new Metric(5,"battery","电池电量","电量","%"),
            new Metric(5,"batteryTime","剩余续航","续航","s")
        };
        internal static Dictionary<string,Metric> Index = All.ToDictionary(m=>m.Key);
        internal static double Value(Dictionary<string,double> v,string key)
        { double n; return v.TryGetValue(key,out n) && !double.IsInfinity(n) ? n : double.NaN; }
        internal string Missing {get{return Unit=="°C"?"NA":"—";}}
        internal string Format(double n, bool compact=false)
        {
            if (double.IsNaN(n) || double.IsInfinity(n)) return Missing;
            string unit=Unit, digits="0";
            if (unit=="s") {
                var t=TimeSpan.FromSeconds(n);
                return (t.Days>0 ? t.Days+(compact?"d ":" 天 ") : "") + t.ToString(compact?@"hh\:mm":@"hh\:mm\:ss");
            }
            if (unit=="B/s" || unit=="B") {
                int i=0;
                while(n>=1024 && i<4){n/=1024;i++;}
                unit=(compact ? new[]{"B","K","M","G","T"} : new[]{"B","KiB","MiB","GiB","TiB"})[i]+(unit=="B/s"?"/s":"");
                digits=i==0 || n>=100?"0":n>=10 || compact?"0.#":"0.##";
            } else if(Key=="gpuShared" && n<1){
                n*=1024;digits=n>0&&n<10?"0.##":"0.#";unit=compact?"M":"MiB";
            } else if(unit=="GHz") digits="0.00";
            else if(unit=="GiB") { digits=n>=100?"0.#":"0.0"; if(compact)unit="G"; }
            else if(Key=="queue") digits="0.##";
            else if(Key=="busyDisk" && n<10)digits="0.#";
            else if(!compact && (unit=="%" || unit=="W"))digits="0.#";
            else if(compact && unit=="" && n>=100000) {n/=1000;unit="k";digits="0.#";}
            return n.ToString(digits,CultureInfo.InvariantCulture)+(compact || unit==""?"":" ")+unit;
        }
        internal string Text(Sample s,bool compact=false) {
            string display=Format(Value(s.Values,Key),compact),drive;
            if(Key=="busyDisk" && display!="—" && s.Info.TryGetValue("busyDrive",out drive))
                return drive+" "+display;
            return display;
        }
    }

    internal sealed class History
    {
        internal sealed class Row { public DateTime Time; public Dictionary<string,double> Data; public string Drive; }
        internal readonly List<Row> Rows = new List<Row>();
        internal void Put(Sample s) {
            DateTime t = DateTime.UtcNow;
            if(Rows.Count>0 && Rows.Last().Time>t) Rows.Clear();
            string drive;s.Info.TryGetValue("busyDrive",out drive);
            Rows.Add(new Row{Time=t,Data=new Dictionary<string,double>(s.Values),Drive=drive});
            while(Rows.Count>0 && (Rows.Count>1900 || (t-Rows[0].Time).TotalSeconds>900)) Rows.RemoveAt(0);
        }
        internal int First(int seconds) {
            if(Rows.Count==0) return 0;
            int i = Rows.Count-1;
            DateTime start = Rows[i].Time.AddSeconds(-seconds);
            while(i>0 && Rows[i-1].Time>=start)i--;
            return i;
        }
        internal void Export(string file) {
            using(var w=new StreamWriter(file,false,new UTF8Encoding(true))){
                w.WriteLine("本地时间,"+string.Join(",", Metric.All.Select(m=>m.Name+(m.Unit==""?"":" ("+m.Unit+")")))+",最忙盘符");
                foreach(var row in Rows){
                    w.Write(row.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff"));
                    foreach(var m in Metric.All) {
                        var n=Metric.Value(row.Data,m.Key); w.Write(",");
                        if(!double.IsNaN(n)) w.Write(n.ToString("0.####",CultureInfo.InvariantCulture));
                        else if(m.Unit=="°C")w.Write(m.Missing);
                    }
                    w.WriteLine(","+row.Drive);
                }
            }
        }
    }

    public sealed class Prefs
    {
        public List<string> Panel = Defaults(false), Bar = Defaults(true), MiniItems=new List<string>("cpu cpuTemp gpu gpuTemp ram vram down up".Split(' '));
        public bool MiniDate=true,MiniClock=true,MiniWeather=true,MiniNote=true;
        public List<string> Notes=new List<string>();
        public int NoteIndex;

        // Only the list and selection are persisted, without a duplicate draft.
        internal string CurrentNote {
            get {return Notes.Count==0?"":Notes[NoteIndex];}
            set {
                if(Notes.Count==0){
                    if(string.IsNullOrEmpty(value))return;
                    AddNote();
                }
                Notes[NoteIndex]=value??"";
            }
        }
        internal void AddNote(){
            Notes.Add("");
            NoteIndex=Notes.Count-1;
        }
        internal void MoveNote(int delta){
            if(Notes.Count==0){NoteIndex=0;return;}
            int next=(int)(((long)NoteIndex+delta)%Notes.Count);
            NoteIndex=next<0?next+Notes.Count:next;
        }
        internal void DeleteNote(){
            if(Notes.Count!=0)Notes.RemoveAt(NoteIndex);
            NoteIndex=Clamp(NoteIndex,0,Math.Max(0,Notes.Count-1));
        }
        public int WeatherMode;
        public string WeatherCity="";
        public double WeatherLat,WeatherLon;
        public bool LauncherOn=true, NativeLauncher=true;
        public int LauncherPosition=0, LauncherInset=0, TerminalScale=86, TerminalTransparency=0, TerminalBlur=70, TerminalPieces=7;
        public bool TerminalPortrait=true, TerminalFrequent=true;
        public bool TerminalOrbit=true, TerminalMotion=true;
        public Dictionary<string,int> TerminalRuns=new Dictionary<string,int>();
        public List<string> MenuPins=DefaultPins();
        public static List<string> DefaultPins(){return new List<string>("desktop downloads docs pictures trash calc notepad tasks audio network".Split(' '));}
        public bool Rank=true, BarOn=true, BarAllScreens=true, DoubleRow=true, HideFull=true, Top, TrayClose=true, ShowBanner=true, MiniOn=true;
        public int Position=0, Offset=0, Opacity=42, Style=6, Interval=1000, Range=60;
        public int GlassTransparency=76,GlassBlur=32,GlassTone=0, MapDensity=52, WidgetTransparency=58, WidgetBlur=96;
        public bool? Win10TaskbarBlur;
        public int TaskbarContours=76, PanelContours=52, ContourDensity=60;
        public bool WidgetPin=false,WidgetArt=true,MiniCompact=false;
        public double LogoHue=LogoColor.DefaultH, LogoSaturation=LogoColor.DefaultS, LogoBrightness=LogoColor.DefaultB;
        public bool LogoInTray=false;
        public int AppIconMode;
        public string IconOperator="sweetpie", IconBase="191B1D", PanelBase="E2E6E6";
        public bool IconClear,MiniTint;
        public AvatarCrop IconCrop=new AvatarCrop();
        public bool AutoArtwork=true, SensorLink=true;
        public string IslandAvatar="sweetpie";
        public bool RandomAvatarOnStart, RandomAvatarOnCycle;
        public int RandomAvatarSource;
        public string LastStartPortrait="";
        public bool AutoAvatars=true;
        public long AvatarCheckedUtc;
        public Dictionary<string,AvatarCrop> AvatarCrops=new Dictionary<string,AvatarCrop>();
        public bool IslandOn=true, IslandHideFull=false,IslandGlass=true;
        public int IslandTint=58,IslandBlur=40,IslandContours=72;
        public bool IslandLyrics,OnlineLyrics,TranslateLyrics=true,CalibrateLyrics=true;
        public string LyricFolder="";
        public int LyricOffset;
        public int IslandSeconds=5,IslandInset=18,IslandScale=100,IslandOpacity=92;
        public List<string> IslandItems=IslandReading.Keys.ToList(), IslandOrder=IslandReading.Keys.ToList();
        public bool LiveGlass=false;
        public int LiveRate=30;
        public bool Liquid=true, LiquidWidget=true, LiquidPanel=true, LiquidBar=true;
        public int Refraction=65,Edge=50,Dispersion=35,Highlight=72,CenterPower=62,Relief=72;
        public string PinnedArtwork="";
        public Dictionary<string,PictureFrame> Frames=new Dictionary<string,PictureFrame>();
        public long ArtworkCheckedUtc;
        public double? WidgetX,WidgetY;
        // The two cards are placed in virtual desktop pixels, including
        // negative origins on monitors left of or above the primary screen.
        public double? WeatherX,WeatherY,NoteX,NoteY;
        // Keyed by the sorted monitor bounds and DPI. Each value contains
        // three nullable (x,y) pairs in virtual desktop pixels.
        public Dictionary<string,int?[]> DesktopLayouts=new Dictionary<string,int?[]>();
        public int Revision=6;
        public bool PeripheralEnabled=true,PeripheralMini=true,PeripheralBar=true;
        public int PeripheralSeconds=5;
        // Save only local, opaque device keys and display preferences.
        public Dictionary<string,int> PeripheralViews=new Dictionary<string,int>();
        public int Material=1, Tint=42;
        public bool Alarm=false;
        public int CpuLimit=95, RamLimit=90, HeatLimit=85;
        public double Width=1184, Height=812;
        public static List<string> Defaults(bool bar) {
            return new List<string>((bar?"cpu cpuTemp gpu gpuTemp down up ram busyDisk":"cpu cpuTemp freq logical gpu gpuTemp gpuPower ram ramUsed ramFree down up rx tx read write active diskFree uptime").Split(' '));
        }
        internal static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RelayMonitor");
        internal static string FilePath { get { return Path.Combine(Folder,"layout.json"); } }
        // Multiple 4K notes can exceed JavaScriptSerializer's default size.
        static JavaScriptSerializer LayoutSerializer(){
            return new JavaScriptSerializer{MaxJsonLength=16*1024*1024};
        }
        static Prefs ReadLayout(string json){
            var serializer=LayoutSerializer();
            var fields=(IDictionary<string,object>)serializer.DeserializeObject(json);
            object notes,legacy,index;
            // An explicit empty list means the last note was deleted. Never
            // import old text over it or write a second copy back to disk.
            if(!fields.TryGetValue("Notes",out notes)||notes==null){
                string text=fields.TryGetValue("NoteText",out legacy)?legacy as string:null;
                fields["Notes"]=string.IsNullOrWhiteSpace(text)?new string[0]:new[]{text};
            }
            // A missing or corrupt cursor must not discard the entire profile.
            int selected=0;
            if(fields.TryGetValue("NoteIndex",out index))
                int.TryParse(Convert.ToString(index,CultureInfo.InvariantCulture),out selected);
            fields.Remove("NoteIndex");
            object layouts;
            fields.TryGetValue("DesktopLayouts",out layouts);
            fields.Remove("DesktopLayouts");
            var p=serializer.ConvertToType<Prefs>(fields);
            // Isolate invalid entries from the rest of the user's profile.
            var saved=layouts as IDictionary<string,object>;
            if(saved!=null)foreach(var item in saved){
                var coords=item.Value as object[];
                if(coords==null||coords.Length!=6||coords.Any(v=>v!=null&&!(v is int)))continue;
                var points=coords.Select(v=>(int?)v).ToArray();
                if(points[0].HasValue!=points[1].HasValue||points[2].HasValue!=points[3].HasValue||
                    points[4].HasValue!=points[5].HasValue)continue;
                p.DesktopLayouts[item.Key]=points;
            }
            for(int i=0;i<p.Notes.Count;i++)if(p.Notes[i]==null)p.Notes[i]="";
            p.NoteIndex=Clamp(selected,0,Math.Max(0,p.Notes.Count-1));
            return p;
        }
        internal static Prefs Load(){
            try{
                string json=File.ReadAllText(FilePath);
                var p=ReadLayout(json);
                if(json.IndexOf("\"Revision\"",StringComparison.Ordinal)<0){
                    p.MiniOn=true;p.Style=6;p.Revision=2;
                    if(p.Bar.SequenceEqual("cpu ram gpu gpuTemp down up".Split(' ')))
                        p.Bar=new List<string>("cpu cpuTemp gpu gpuTemp down up ram".Split(' '));
                    else if(!p.Bar.Contains("cpuTemp"))p.Bar.Insert(p.Bar.IndexOf("cpu")+1,"cpuTemp");
                    if(p.MiniItems.Contains("cpu")&&!p.MiniItems.Contains("cpuTemp"))p.MiniItems.Insert(p.MiniItems.IndexOf("cpu")+1,"cpuTemp");
                }
                p.WeatherCity=p.WeatherCity??"";
                if(p.WeatherMode<0||p.WeatherMode>3||p.WeatherMode==3&&(string.IsNullOrWhiteSpace(p.WeatherCity)||
                    !(Math.Abs(p.WeatherLat)<=90&&Math.Abs(p.WeatherLon)<=180)))p.WeatherMode=0;
                // A previous install keeps its floating button and placement until the user switches.
                if(json.IndexOf("\"NativeLauncher\"",StringComparison.Ordinal)<0)p.NativeLauncher=false;
                p.LauncherPosition=Clamp(p.LauncherPosition,0,3);
                p.LauncherInset=Clamp(p.LauncherInset,0,p.LauncherPosition==3?10000:600);
                p.TerminalScale=Clamp(p.TerminalScale,50,98);
                p.TerminalTransparency=Clamp(p.TerminalTransparency,0,100);
                p.TerminalBlur=Clamp(p.TerminalBlur,0,100);
                p.TerminalPieces=Clamp(p.TerminalPieces,5,10);
                p.TerminalRuns=(p.TerminalRuns??new Dictionary<string,int>()).Where(e=>e.Key.Length==64&&e.Key.All(Uri.IsHexDigit)&&e.Value>0)
                    .OrderByDescending(e=>e.Value).Take(512).ToDictionary(e=>e.Key,e=>Math.Min(1000000,e.Value));
                if(p.MenuPins==null)p.MenuPins=DefaultPins();
                p.MenuPins=p.MenuPins.Take(10).Select(x=>x==null||x.Length>200?"":x).ToList();
                while(p.MenuPins.Count<10)p.MenuPins.Add("");
                p.RandomAvatarSource=Clamp(p.RandomAvatarSource,0,2);
                if(p.AvatarCrops==null)p.AvatarCrops=new Dictionary<string,AvatarCrop>();
                if(string.IsNullOrWhiteSpace(p.IslandAvatar))p.IslandAvatar="sweetpie";
                p.IslandOrder=IslandReading.Clean(p.IslandOrder).Union(IslandReading.Keys).ToList();
                var wanted=IslandReading.Clean(p.IslandItems);
                p.IslandItems=p.IslandOrder.Where(wanted.Contains).ToList();
                p.LyricOffset=Clamp(p.LyricOffset,-10000,10000);
                p.LyricFolder=p.LyricFolder??"";
                p.IslandSeconds=Clamp(p.IslandSeconds,1,60);p.IslandInset=Clamp(p.IslandInset,0,120);
                p.IslandTint=Clamp(p.IslandTint,0,100);p.IslandBlur=Clamp(p.IslandBlur,0,100);
                p.IslandContours=Clamp(p.IslandContours,0,100);
                p.IslandScale=Clamp(p.IslandScale,75,150);p.IslandOpacity=Clamp(p.IslandOpacity,50,100);
                if(p.Frames==null)p.Frames=new Dictionary<string,PictureFrame>();
                p.Panel=p.Panel.Where(Metric.Index.ContainsKey).Distinct().ToList();
                p.Bar=p.Bar.Where(Metric.Index.ContainsKey).Distinct().ToList();
                p.MiniItems=p.MiniItems.Where(Metric.Index.ContainsKey).Distinct().ToList();
                if(p.Revision<3){
                    // Migrate the old opaque preset once. Keep user edits on later starts.
                    if(p.Opacity==93)p.Opacity=42;
                    if(p.Bar.Count%2==1 && p.Bar.Last()=="ram" && !p.Bar.Contains("busyDisk"))
                        p.Bar.Add("busyDisk");
                    p.Revision=3;
                }
                // The previous capture mode could hide every surface from the viewer.
                if(p.Revision<4){p.LiveGlass=false;p.Revision=4;}
                if(p.Revision<5){
                    if(IslandReading.Keys.Where(k=>k!="weather"&&k!="peripherals").All(p.IslandItems.Contains)&&!p.IslandItems.Contains("weather"))p.IslandItems.Add("weather");
                    p.Revision=5;
                }
                if(p.Revision<6){
                    if(!p.IslandItems.Contains("peripherals"))p.IslandItems.Add("peripherals");
                    p.Revision=6;
                }
                if(p.PeripheralViews==null)p.PeripheralViews=new Dictionary<string,int>();
                if(!new[]{2,5,10,30}.Contains(p.PeripheralSeconds))p.PeripheralSeconds=5;
                if(!new[]{500,1000,2000,5000}.Contains(p.Interval))p.Interval=1000;
                if(!new[]{60,300,900}.Contains(p.Range))p.Range=60;
                p.Opacity=Clamp(p.Opacity,0,100);p.Offset=Clamp(p.Offset,0,1600);
                p.Position=Clamp(p.Position,0,1);p.Style=Clamp(p.Style,0,6);
                p.GlassTransparency=Clamp(p.GlassTransparency,0,100);p.GlassBlur=Clamp(p.GlassBlur,0,60);
                p.GlassTone=Clamp(p.GlassTone,0,2);p.MapDensity=Clamp(p.MapDensity,0,100);
                p.TaskbarContours=Clamp(p.TaskbarContours,0,100);
                p.PanelContours=json.IndexOf("\"PanelContours\"",StringComparison.Ordinal)<0?p.MapDensity:Clamp(p.PanelContours,0,100);
                if(p.ContourDensity!=35&&p.ContourDensity!=100)p.ContourDensity=60;
                if(p.LiveRate!=15&&p.LiveRate!=30&&p.LiveRate!=60)p.LiveRate=30;
                p.CenterPower=Clamp(p.CenterPower,0,100);p.Relief=Clamp(p.Relief,0,100);
                p.Refraction=Clamp(p.Refraction,0,100);p.Edge=Clamp(p.Edge,0,100);
                p.Dispersion=Clamp(p.Dispersion,0,100);p.Highlight=Clamp(p.Highlight,0,100);
                p.AppIconMode=Clamp(p.AppIconMode,0,3);
                if(p.IconCrop==null)p.IconCrop=new AvatarCrop();
                p.IconBase=IconHex(p.IconBase,"191B1D");
                p.PanelBase=IconHex(p.PanelBase,"E2E6E6");
                p.LogoHue=LogoColor.Limit(p.LogoHue,360,LogoColor.DefaultH);
                p.LogoSaturation=LogoColor.Limit(p.LogoSaturation,100,LogoColor.DefaultS);
                p.LogoBrightness=LogoColor.Limit(p.LogoBrightness,100,LogoColor.DefaultB);
                p.WidgetTransparency=Clamp(p.WidgetTransparency,0,100);p.WidgetBlur=Clamp(p.WidgetBlur,0,100);
                p.Material=Clamp(p.Material,0,2);p.Tint=Clamp(p.Tint,0,100);
                p.CpuLimit=Clamp(p.CpuLimit,1,100);p.RamLimit=Clamp(p.RamLimit,1,100);p.HeatLimit=Clamp(p.HeatLimit,40,110);
                return p;
            }catch{return new Prefs();}
        }
        internal static string IconHex(string value,string fallback){
            return value!=null&&value.Length==6&&value.All(Uri.IsHexDigit)?value.ToUpperInvariant():fallback;
        }
        internal static int Clamp(int n,int min,int max){return Math.Max(min,Math.Min(max,n));}
        internal bool Save(){
            try{
                Directory.CreateDirectory(Folder);
                string tmp=FilePath+".new";
                File.WriteAllText(tmp,LayoutSerializer().Serialize(this),new UTF8Encoding(false));
                if(File.Exists(FilePath)) File.Replace(tmp,FilePath,null); else File.Move(tmp,FilePath);
                return true;
            }catch{return false;}
        }
    }
}
