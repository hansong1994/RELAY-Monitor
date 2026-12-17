using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Windows.Input;
using Microsoft.Win32;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;
namespace Relay
{
    internal partial class Main
    {
        int selectGroup=-1;
        static void SetIncluded(List<string> list,string key,bool on){
            if(!on)list.Remove(key);
            else if(!list.Contains(key))list.Add(key);
        }
        void SetBarItem(string key,bool on){
            if(!on){p.Bar.Remove(key);return;}
            if(p.Bar.Contains(key))return;
            // Restore pairs after toggling either reading without disturbing other columns.
            string[] pairs={"cpu","cpuTemp","gpu","gpuTemp","ram","busyDisk","down","up"};
            int slot=Array.IndexOf(pairs,key);
            int partner=slot<0?-1:p.Bar.IndexOf(pairs[slot^1]);
            if(partner>=0)p.Bar.Insert(partner+(slot%2),key);
            else p.Bar.Add(key);
        }
        void Preset(int mode,bool barOnly=false){
            if(!barOnly){
                p.Panel=mode==0?Prefs.Defaults(false):mode==1?new List<string>{"cpu","gpu","ram","down","up","read","write"}:
                    mode==2?Metric.All.Where(m=>!double.IsNaN(Num(m.Key))).Select(m=>m.Key).ToList():new List<string>();
                p.Rank=mode==0||mode==2;
            }
            if(barOnly)p.Bar=mode==0?Prefs.Defaults(true):mode==1?new List<string>{"cpu","ram","gpu"}:mode==2?new List<string>{"down","up"}:new List<string>();
            Changed();if(barOnly)ConfigureBar();Navigate(page,true);
        }
        FrameworkElement Options(string[] names,int index,Action<int> choice){
            var group=Stack(true);
            for(int j=0;j<names.Length;j++){
                int n=j;
                Add(group,Pad(Btn(names[j],()=>choice(n),j==index?Ink:B("#92FFFFFF"),j==index?White:Ink,31,12,13),1));
            }
            return group;
        }
        Grid SettingRow(string title,UIElement control,string subtitle=null,double h=53){
            var grid=GridOf("* a");
            grid.Height=h;
            var desc=Stack();desc.VerticalAlignment=V.Center;
            Add(desc,T(title,14,Ink,true));
            if(subtitle!=null){var label=Pad(T(subtitle,12,Muted),0,4);label.ToolTip=subtitle;Add(desc,label);}
            Add(grid,Pad(desc,0,0,12));Add(grid,control,1);
            return grid;
        }
        FrameworkElement Slide(int n,int min,int max,int step,string unit,Action<int> act,double width=172){
            var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=step,SmallChange=step,LargeChange=step*3,IsSnapToTickEnabled=true,
                IsMoveToPointEnabled=true,Value=n,Width=width,VerticalAlignment=V.Center};
            var label=T(n+unit,14,Ink,true,Din);label.Width=64;label.TextAlignment=TextAlignment.Right;
            slider.ValueChanged+=delegate{int k=(int)Math.Round(slider.Value);label.Text=k+unit;act(k);Changed();};
            return Row(slider,label);
        }
        const string Win10FrostHint="系统磨砂　0 关闭　·　1–50 模糊　·　51–100 亚克力";
        void UpdateOption(){Changed();ConfigureBar();Navigate(page,true);}
        FrameworkElement TaskbarPage(){
            var wrap=Pad(Stack(),24,0,24,14);
            var state=T("",13,Ink,true);state.MaxWidth=320;
            Watch(delegate{state.Text=bar==null?"":bar.Status;state.ToolTip=state.Text;});
            Add(wrap,PageHeading("任务栏","TASKBAR",Row(state,Pad(MetricButton(4),16),Pad(BackButton(),8))));
            bool glass=p.Style==6,alignLeft=p.Position==0,light=true;
            try{light=Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",1))!=0;}catch{}
            var preview=GridOf("*");preview.Height=76;preview.ClipToBounds=true;
            var wallpaper=Box(Ghost);
            wallpaper.Background=artwork.IsLocal||artwork.ReadFrame(p,false)!=null?artwork.Banner(p,wallpaper):artwork.Cover(false,true);
            wallpaper.Margin=new Thickness(-60);
            var blur=new System.Windows.Media.Effects.BlurEffect{RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance};
            if(glass)wallpaper.Effect=blur;
            Add(preview,wallpaper);
            var tint=Add(preview,Box(glass?(p.GlassTone==1||p.GlassTone==0&&light?Soft:Dark):p.Style==2?B("#3710161C"):Ghost));
            var sampleTexture=Contours.TaskbarTexture.Clone();
            sampleTexture.Transform=new ScaleTransform(1.4,1.4);
            sampleTexture.Freeze();
            var map=Add(preview,Box(sampleTexture));
            map.IsHitTestVisible=false;
            if(p.Style==1||p.Style==3){
                var edge=Box(Ink,null,4);edge.VerticalAlignment=V.Top;Add(preview,edge);
                var marks=GridOf("a * a");marks.VerticalAlignment=V.Top;
                Add(marks,Stripes(68,4,Yellow));Add(marks,Stripes(68,4,Yellow),2);Add(preview,marks);
            }
            var label=Box(B("#DE191B1D"),Pad(Row(Stripes(22,8,Yellow),Pad(T("效果预览",12,White,true),8)),11,0,11),26);
            label.HorizontalAlignment=alignLeft?H.Right:H.Left;
            label.ToolTip="使用所选图片模拟背景，实际效果以桌面任务栏为准。";
            Add(preview,Pad(label,18,0,18));
            var logoButton=Btn(LauncherSample(25),OpenTerminal,p.NativeLauncher?Dark:Yellow,Ink,36,0);
            logoButton.HorizontalAlignment=alignLeft?H.Left:H.Right;logoButton.Width=36;
            logoButton.ToolTip="打开个人终端";
            Add(preview,Pad(logoButton,18,0,18));
            var bandView=new Image{Stretch=Stretch.Uniform,Height=p.DoubleRow?52:38,VerticalAlignment=V.Center};
            Action updatePreview=delegate{bandView.Source=Taskbar.Preview(BarReadings(),p.DoubleRow,p.Opacity,glass&&p.Liquid&&p.LiquidBar,p.Refraction,p.Edge,p.Dispersion,p.Highlight,p.CenterPower,p.Relief*p.TaskbarContours/100);};
            Watch(updatePreview);
            var noData=Box(B("#DF1C2022"),Pad(T("",13,White),13,0,13),34);
            bandView.HorizontalAlignment=noData.HorizontalAlignment=alignLeft?H.Left:H.Right;
            Add(preview,bandView);Add(preview,Pad(noData,18,0,18));
            Action repaint=delegate{
                if(glass){blur.Radius=BarBlur;tint.Opacity=1-p.GlassTransparency/100d;}
                bool liquid=glass&&p.Liquid&&p.LiquidBar;
                map.Background=liquid?Taskbar.LiquidPreview(p.Refraction,p.Edge,p.Dispersion,p.Highlight,p.TaskbarContours,p.CenterPower,p.Relief*p.TaskbarContours/100):sampleTexture;
                map.Opacity=liquid?1:p.Style==0?0:p.TaskbarContours/100d;
                updatePreview();
                logoButton.Visibility=p.LauncherOn?Visibility.Visible:Visibility.Collapsed;
                double start=p.LauncherOn?64:18;
                noData.Margin=new Thickness(start,0,start,0);
                double shift=start+Math.Min(115,p.Offset*.35);
                bandView.Margin=alignLeft?new Thickness(shift,8,150,8):new Thickness(150,8,shift,8);
                bool data=p.BarOn&&(p.Bar.Count>0||BarBatteries().Count>0);
                bandView.Visibility=data?Visibility.Visible:Visibility.Collapsed;
                noData.Visibility=data?Visibility.Collapsed:Visibility.Visible;
                ((TextBlock)noData.Child).Text=p.BarOn?"在「选择指标」中添加任务栏项目":"数据条已隐藏";
            };
            repaint();
            Add(wrap,PanelOf(preview,false,0));
            var screens=GridOf("* a");
            var info=Stack();
            Add(info,T("同步到副屏",14,Ink,true));
            var detail=T("",12,Muted);
            Action describe=delegate {
                string s=bar!=null?bar.SecondaryStatus:p.BarAllScreens?
                    "各屏独立避开图标，共用性能数据、等高线和玻璃设置。":"只在主屏显示数据和材质。";
                detail.Text=s.Replace("\n","    /    ");
                detail.ToolTip=s;
            };
            Add(info,Pad(detail,0,4));
            Add(screens,Pad(info,0,0,12));
            var sync=Switch("同步到副屏",p.BarAllScreens,v=>{p.BarAllScreens=v;Changed();ConfigureBar();describe();});
            sync.ToolTip="在所有横向任务栏同步性能数据、等高线和玻璃效果。黄色开始按钮保留在主屏。";
            Add(screens,sync,1);
            describe(); Watch(describe);
            Add(wrap,Pad(SectionPanel("screens",screens,12),0,10));
            var menuLink=ActionBtn("\uECAA","开始菜单设置",()=>Navigate(16));
            Add(wrap,Pad(SettingRow("个人终端",menuLink,p.NativeLauncher?"系统图标可在任务栏应用之间直接拖动排序。":"按住黄色按钮可拖到空白处。切换系统图标可排入应用之间。",54),0,8));
            var layout=GridOf("* 14 *");
            Add(wrap,Pad(layout,0,12));
            var style=Stack();
            Add(style,Topline("整条任务栏","MATERIAL",ActionBtn("\uE790","折射设置",()=>OpenOptics(4))));
            var opts=new UniformGrid{Rows=1,Columns=5};
            string[] names={p.Liquid&&p.LiquidBar?"液态玻璃":"毛玻璃","系统原样","工业黄线","石墨着色","动态切换"};
            for(int i=0;i<names.Length;i++){
                int k=i==0?6:i-1;
                var btn=Btn(names[i],()=>{p.Style=k;UpdateOption();},p.Style==k?Yellow:B("#A0FFFFFF"),Ink,35,2);
                if(i==0||p.Style==k)btn.FontWeight=FontWeights.Bold;
                Add(opts,Pad(btn,0,0,i==4?0:4));
            }
            Add(style,opts);
            string prompt=glass&&PlatformSupport.IsWindows10?"Windows 10 · 系统固定模糊强度，透明度可单独调节。":
                glass?"透明度越高，透出的背景越多。模糊半径为 0 时保留原始细节。":
                p.Style==3?"前台窗口最大化时切换至石墨色，其他时候显示工业黄线。":"切换到玻璃样式后可设置透明度、模糊与色调。";
            var tip=T(prompt,12,Muted);tip.Height=35;tip.Padding=new Thickness(0,9,0,0);tip.ToolTip=prompt;
            Add(style,tip);
            Add(style,Line());
            var glassControls=Stack();glassControls.IsEnabled=glass;glassControls.Opacity=glass?1:.58;
            Add(glassControls,SettingRow("任务栏透明度",Slide(p.GlassTransparency,0,100,1," %",v=>{p.GlassTransparency=v;repaint();ConfigureBar();}),null,43));
            if(PlatformSupport.IsWindows10)
                Add(glassControls,SettingRow("系统模糊",Switch("任务栏系统模糊",BarBlur>0,v=>{p.Win10TaskbarBlur=v;Changed();repaint();ConfigureBar();}),null,43));
            else Add(glassControls,SettingRow("模糊半径",Slide(p.GlassBlur,0,60,1," px",v=>{p.GlassBlur=v;repaint();ConfigureBar();}),null,43));
            Add(glassControls,SettingRow("玻璃色调",Options(new[]{"自动","亮色","石墨"},p.GlassTone,i=>{p.GlassTone=i;UpdateOption();}),null,43));
            Add(style,glassControls);
            var depth=Slide(p.TaskbarContours,0,100,1," %",v=>{p.TaskbarContours=v;repaint();ConfigureBar();});
            depth.IsEnabled=p.Style!=0;
            Add(style,SettingRow("任务栏等高线强度",depth,null,40));
            Add(layout,SectionPanel("taskbar",style,14));
            var pos=Stack();
            var toggle=Switch("显示任务栏数据条",p.BarOn,v=>{p.BarOn=v;repaint();Changed();ConfigureBar();});
            Add(pos,Topline("显示性能数据条","TELEMETRY",toggle));
            Add(pos,Line());
            Add(pos,SettingRow("外设电量",ActionBtn("\uE83F","选择设备",()=>OpenPeripherals(4)),null,40));
            Add(pos,SettingRow("排列方式",Options(new[]{"单行","双行"},p.DoubleRow?1:0,i=>{p.DoubleRow=i==1;UpdateOption();}),null,40));
            Add(pos,SettingRow("对齐位置",Options(new[]{"空闲区左侧","空闲区右侧"},p.Position,i=>{p.Position=i;UpdateOption();}),null,40));
            Add(pos,SettingRow("向内偏移",Slide(p.Offset,0,1600,5," DIP",v=>{p.Offset=v;repaint();ConfigureBar();}),null,40));
            Add(pos,SettingRow("数据条背景透明度",Slide(100-p.Opacity,0,100,1," %",v=>{p.Opacity=100-v;repaint();ConfigureBar();},153),null,40));
            Add(pos,SettingRow("全屏时自动隐藏",Switch("全屏时自动隐藏",p.HideFull,v=>{p.HideFull=v;Changed();ConfigureBar();}),null,40));
            Add(layout,SectionPanel("strip",pos,14),2);
            var actions=Row(Btn("默认",()=>Preset(0,true),Ice),Pad(Btn("负载",()=>Preset(1,true),Ice),4),Pad(Btn("网速",()=>Preset(2,true),Ice),4),Pad(Btn("清空",()=>Preset(3,true),Ice),4));
            Add(wrap,Topline("显示顺序","ORDER",actions));
            var order=new UniformGrid{Columns=2};
            for(int i=0;i<p.Bar.Count;i++){
                int place=i;string key=p.Bar[i];
                var row=GridOf("36 * a a a");
                Add(row,T((i+1).ToString("00"),13,Muted,true,Mono));Add(row,T(Metric.Index[key].Name,14,Ink,true),1);
                var back=Btn(I("\uE70E",12),()=>MoveBar(place,-1),Ghost);back.IsEnabled=i>0;back.ToolTip="向前移动";
                var next=Btn(I("\uE70D",12),()=>MoveBar(place,1),Ghost);next.IsEnabled=i<p.Bar.Count-1;next.ToolTip="向后移动";
                Add(row,back,2);Add(row,next,3);
                var remove=Btn(I("\uE711",13),()=>{p.Bar.Remove(key);UpdateOption();},Ghost);remove.ToolTip="移除";Add(row,remove,4);
                Add(order,Pad(Box(Ice,Pad(row,14,0,6),38),0,0,6,4));
            }
            Add(wrap,order);Add(wrap,Pad(T("CPU、GPU 的占用率和温度相邻时共用名称。DISK 每秒显示最忙盘符和活动时间。空间不足时每 4 秒翻页。",12,Muted),0,8));
            return wrap;
        }
        void MoveBar(int i,int delta){
            string tmp=p.Bar[i];p.Bar.RemoveAt(i);p.Bar.Insert(i+delta,tmp);UpdateOption();
        }
        void OpenLink(string addr){
            try{Process.Start(new ProcessStartInfo(addr){UseShellExecute=true});}catch(Exception e){Notify(e.Message);}
        }
        const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool AutoStart(){
            try{using(var key=Registry.CurrentUser.OpenSubKey(StartupKey))return key!=null && key.GetValue("RelayMonitor")!=null;}catch{return false;}
        }
        void ChangeStartup(bool enabled){
            try{
                using(var key=Registry.CurrentUser.CreateSubKey(StartupKey)){
                    if(enabled)key.SetValue("RelayMonitor","\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --tray");
                    else key.DeleteValue("RelayMonitor",false);
                }
            }catch(Exception e){Notify(e.Message);Navigate(15,true);}
        }
        FrameworkElement PanelSettings(){
            var wrap=Pad(Stack(),24,0,24,12);
            Add(wrap,PageHeading("主面板外观","PANEL",Row(ActionBtn("\uE9E9","总览指标",()=>OpenMetrics(0)),Pad(BackButton(),8))));
            var top=GridOf("* 14 *");
            var appearance=Stack();
            var material=T(glassLabel,13,Muted);
            Add(appearance,Topline("面板材质","MATERIAL",material));
            Add(appearance,SettingRow("背景效果",Options(new[]{"实色","毛玻璃","系统亚克力"},p.Material,i=>{p.Material=i;Material();Changed();Navigate(13,true);}),null,42));
            var control=Slide(p.Tint,0,100,1," %",v=>{p.Tint=v;Material();material.Text=glassLabel;},176);
            control.IsEnabled=p.Material!=0;
            Add(appearance,SettingRow("底色浓度",control,null,42));
            Add(appearance,SettingRow("等高线强度",Slide(p.PanelContours,0,100,1," %",v=>{p.PanelContours=v;ApplyPanelLens();},176),null,42));
            Add(top,PanelOf(appearance,false,14));
            var other=Stack();
            Add(other,Topline("窗口与总览","PANEL",ActionBtn("\uE790","折射设置",()=>OpenOptics(13))));
            var topmost=Switch("主面板置顶",p.Top,v=>{Topmost=p.Top=v;pin.Foreground=v?Yellow:White;Changed();});
            Watch(()=>topmost.IsChecked=p.Top);
            Add(other,SettingRow("主面板置顶",topmost,null,42));
            Add(other,SettingRow("显示总览插画",Switch("显示总览插画",p.ShowBanner,v=>{p.ShowBanner=v;Changed();}),null,42));
            Add(other,SettingRow("背景与构图",Btn("插画图库  →",()=>GalleryFor(13),White),"总览与桌面工具可分别调整构图。",42));
            Add(top,PanelOf(other,false,14),2);Add(wrap,top);
            var entry=SettingLink(new SettingEntry("图标与底色","应用图标、主界面底色、终末地 Logo 的 HSB 配色","\uE790","",OpenBranding),true);
            Add(wrap,Pad(PanelOf(entry,false,0),0,14));
            Add(wrap,Pad(T("可在「图标与底色」中自定义主面板底色和 Logo，也可以同步桌面工具的底色。",13,Muted),0,12));
            return wrap;
        }
        FrameworkElement GeneralSettings(){
            var wrap=Pad(Stack(),24,0,24,18);
            Add(wrap,PageHeading("常规与提醒","GENERAL",BackButton()));
            var grid=GridOf("* 14 *");
            var l=Stack();var r=Stack();
            Add(l,Topline("采样与启动","SYSTEM"));
            var intervals=new[]{500,1000,2000,5000};
            Add(l,SettingRow("刷新间隔",Options(new[]{"0.5 秒","1 秒","2 秒","5 秒"},Array.IndexOf(intervals,p.Interval),i=>{p.Interval=intervals[i];timer.Interval=TimeSpan.FromMilliseconds(p.Interval);Changed();Navigate(15,true);})));
            Add(l,SettingRow("登录时启动",Switch("登录时启动",AutoStart(),ChangeStartup),"自动恢复上次启用的工具。"));
            Add(l,SettingRow("关闭主面板后继续监测",Switch("关闭主面板后继续监测",p.TrayClose,v=>{p.TrayClose=v;Changed();}),"关闭后保留托盘图标与已启用的工具。",62));
            Add(l,Line());
            var mode=PlatformSupport.IsWindows10?"Windows 10 兼容模式":PlatformSupport.SystemName;
            var about=T("RELAY "+PlatformSupport.Release+"  ·  "+mode+"  ·  "+PlatformSupport.Build+" x64\n"+
                "非官方桌面工具。内置插画、头像和标识来自鹰角网络官网。\n"+
                (PlatformSupport.IsWindows10?"任务栏使用 Windows 10 系统效果。":"内置 TranslucentTB 的 ExplorerTAP 组件（GPLv3）。"),12,Muted);
            about.TextWrapping=TextWrapping.Wrap;about.LineHeight=19;Add(l,Pad(about,0,12));
            Add(r,Topline("高负载提醒","ALERTS",Switch("高负载提醒",p.Alarm,v=>{p.Alarm=v;Changed();})));
            Add(r,SettingRow("CPU 占用率",Slide(p.CpuLimit,1,100,1," %",v=>p.CpuLimit=v)));
            Add(r,SettingRow("内存占用率",Slide(p.RamLimit,1,100,1," %",v=>p.RamLimit=v)));
            Add(r,SettingRow("GPU 温度",Slide(p.HeatLimit,40,110,1," °C",v=>p.HeatLimit=v)));
            Add(r,Pad(T("连续 3 次达到阈值后提醒，提醒间隔至少 3 分钟。",12,Muted),0,2,0,15));
            Add(r,Line());
            var s=T("",13,Muted);Watch(()=>s.Text="GPU    "+Info("gpuSource")+"     /     硬件监视器    "+Info("sensors"));
            Add(r,Pad(s,0,12));
            var note=T("在「测温与显卡」首次配置后台测温后，组件会随 RELAY 启停，托盘只显示一个图标。",12,Muted);
            note.TextWrapping=TextWrapping.Wrap;note.LineHeight=19;
            Add(r,Pad(note,0,8,0,14));
            Add(grid,PanelOf(l,false,15));Add(grid,PanelOf(r,false,15),2);
            Add(wrap,grid);
            var bottom=GridOf("* a");
            Add(bottom,T("Ctrl + 1–7  切换页面      /      Ctrl + 空格  暂停或继续      /      Ctrl + E  导出采样记录",12,Muted));
            Add(bottom,Row(Btn("打开配置目录  ↗",delegate{Save();OpenLink(Prefs.Folder);},Ice),Pad(Btn("退出 RELAY",Exit,Ink,White),8)),1);
            Add(wrap,Pad(bottom,0,16));
            return wrap;
        }
    }
}
