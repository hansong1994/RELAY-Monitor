using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        void MoveIsland(int from,int direction){
            int to=from+direction;
            if(to<0||to>=p.IslandOrder.Count)return;
            var key=p.IslandOrder[from];p.IslandOrder.RemoveAt(from);p.IslandOrder.Insert(to,key);
            p.IslandItems=p.IslandOrder.Where(p.IslandItems.Contains).ToList();
            Changed();ConfigureIsland(true);Navigate(10,true);
        }
        FrameworkElement IslandPage(){
            var wrap=Pad(Stack(),24,0,24,8);
            var on=Switch("显示灵动岛",p.IslandOn,v=>{p.IslandOn=v;Changed();ConfigureIsland(true);});
            var avatarBtn=AvatarButton();
            var lyrics=ActionBtn("\uE8D6","网易云歌词",()=>Navigate(18),p.IslandLyrics);
            AutomationProperties.SetName(lyrics,"网易云歌词");
            Add(wrap,PageHeading("灵动岛","STATUS ISLAND",Row(lyrics,Pad(avatarBtn,9),Pad(T("显示灵动岛",14,Ink,true),20),Pad(on,12),Pad(BackButton(),22))));
            var banner=GridOf("*");banner.Height=120;banner.ClipToBounds=true;
            var art=Box(Ghost);
            art.Background=artwork.IsLocal||artwork.ReadFrame(p,false)!=null?artwork.Banner(p,art):artwork.Cover(false,true);
            Add(banner,art);
            var shade=new LinearGradientBrush{StartPoint=new Point(.5,0),EndPoint=new Point(.5,1)};
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(166,23,24,28),0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(36,23,24,28),.48));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(132,23,24,28),1));
            Add(banner,Box(shade));
            var now=T("",12,White,true);
            var live=Row(Box(Yellow,null,7,7),Pad(now,8));
            live.HorizontalAlignment=H.Left;live.VerticalAlignment=V.Top;
            Add(banner,Pad(live,18,15));
            var counter=T("",13,White,true,Mono);counter.HorizontalAlignment=H.Right;counter.VerticalAlignment=V.Top;
            Add(banner,Pad(counter,0,14,18));
            islandPreview=new IslandFace();
            islandPreview.Surface.Preview(art);
            var stage=new Viewbox{Child=islandPreview,Width=IslandFace.W*p.IslandScale/100d,
                Height=IslandFace.H*p.IslandScale/100d,Stretch=Stretch.Uniform};
            var previewRow=Row();
            var prev=Btn(I("\uE76B",14,White),()=>StepIsland(-1,true),B("#B1212124"),White,32,10);
            var next=Btn(I("\uE76C",14,White),()=>StepIsland(1,true),B("#B1212124"),White,32,10);
            AutomationProperties.SetName(prev,"上一项");AutomationProperties.SetName(next,"下一项");
            prev.ToolTip="上一项";next.ToolTip="下一项";
            Add(previewRow,prev);Add(previewRow,Pad(stage,20,0,20));Add(previewRow,next);
            previewRow.HorizontalAlignment=H.Center;previewRow.VerticalAlignment=V.Center;Add(banner,previewRow);
            var dots=Stack(true);dots.HorizontalAlignment=H.Center;dots.VerticalAlignment=V.Bottom;
            Add(banner,Pad(dots,0,0,0,17));
            Add(wrap,PanelOf(banner,false,0));

            var columns=GridOf("* 14 *");var list=Stack();var settings=Stack(); 
            var count=T("",12,Muted,true);
            Add(list,Topline("轮播内容","PLAYLIST",count));
            var indicators=new Dictionary<string,Border>();
            TextBlock batteryText=null,placeText=null,peripheralText=null;
            Button weatherLink=null;
            for(int i=0;i<p.IslandOrder.Count;i++){
                int order=i;
                string key=p.IslandOrder[i];int index=Array.IndexOf(IslandReading.Keys,key);
                string title=IslandReading.Names[index];
                var row=GridOf("5 42 * 33 33 58");row.Height=49;
                Add(list,Line());
                var highlight=Box(Ghost,null,21,4);
                indicators[key]=highlight;Add(row,highlight);
                var icon=IslandFace.Icon(key,Ink);icon.HorizontalAlignment=H.Center;icon.VerticalAlignment=V.Center;Add(row,icon,1);
                var text=Stack();text.VerticalAlignment=V.Center;
                Add(text,T(title,14,Ink,true));
                var desc=T(IslandReading.Descriptions[index],12,Muted);
                if(key=="battery")batteryText=desc;
                Add(text,Pad(desc,0,1));Add(row,text,2);
                if(key=="weather"){
                    placeText=desc;
                    weatherLink=Btn("天气设置",()=>OpenWeatherSettings(10),White,Ink,27,9,12);
                    AutomationProperties.SetName(weatherLink,"天气设置");
                    weatherLink.HorizontalAlignment=H.Right;
                    text.Margin=new Thickness(0,0,75,0);
                    Add(row,Pad(weatherLink,0,0,6),2);
                }else if(key=="peripherals"){
                    peripheralText=desc;
                    var choose=Btn("选择外设",()=>OpenPeripherals(10),White,Ink,27,9,12);
                    AutomationProperties.SetName(choose,"选择外设");
                    choose.HorizontalAlignment=H.Right;
                    choose.ToolTip="设置参与灵动岛轮播的外设";
                    text.Margin=new Thickness(0,0,75,0);
                    Add(row,Pad(choose,0,0,6),2);
                }
                var up=Btn(I("\uE70E",11),()=>MoveIsland(order,-1),Ghost,Ink,30,6);
                var down=Btn(I("\uE70D",11),()=>MoveIsland(order,1),Ghost,Ink,30,6);
                up.IsEnabled=i>0;down.IsEnabled=i<p.IslandOrder.Count-1;
                up.Opacity=up.IsEnabled ? .83 : .17;down.Opacity=down.IsEnabled ? .83 : .17;
                up.ToolTip="上移"+title;down.ToolTip="下移"+title;
                AutomationProperties.SetName(up,"上移"+title);AutomationProperties.SetName(down,"下移"+title);
                Add(row,up,3);Add(row,down,4);
                CheckBox toggle=null;
                toggle=Switch("轮播"+title,p.IslandItems.Contains(key),enabled=>{
                    if(!enabled&&p.IslandItems.Count<=1){
                        toggle.IsChecked=true;Notify("请至少保留一项，或关闭上方的「显示灵动岛」");return;
                    }
                    if(enabled){if(!p.IslandItems.Contains(key))p.IslandItems.Add(key);}
                    else p.IslandItems.Remove(key);
                    p.IslandItems=p.IslandOrder.Where(p.IslandItems.Contains).ToList();
                    Changed();ConfigureIsland(true);
                });
                toggle.HorizontalAlignment=H.Right;Add(row,toggle,5);Add(list,row);
            }
            Add(settings,Topline("每项停留时间","INTERVAL"));
            var intervalGrid=GridOf("* * *");
            var presets=new[]{1,5,10};
            var buttons=new List<Button>();
            Slider seconds=null;
            for(int i=0;i<presets.Length;i++){
                int value=presets[i];
                var b=Btn(value+" 秒",()=>seconds.Value=value,White,Ink,34);
                buttons.Add(b);Add(intervalGrid,Pad(b,i==0?0:3,0,i==2?0:3),i);
            }
            Action mark=delegate{
                for(int j=0;j<buttons.Count;j++){
                    bool selected=p.IslandSeconds==presets[j];
                    buttons[j].Background=selected?Ink:White;buttons[j].Foreground=selected?White:Ink;
                }
            };
            mark();
            Add(settings,intervalGrid);
            var duration=Slide(p.IslandSeconds,1,60,1," 秒",v=>{p.IslandSeconds=v;mark();ConfigureIsland(true);},200);
            seconds=(Slider)((StackPanel)duration).Children[0];
            AutomationProperties.SetName(seconds,"每项停留秒数");
            Add(settings,SettingRow("自定义",duration,null,49));
            Add(settings,T("轮播间隔与性能数据的采样频率相互独立。",12,Muted));
            Add(settings,Pad(Line(),0,14));
            bool frosted=p.IslandGlass&&p.Liquid;
            var opticLink=Btn("折射设置",()=>OpenOptics(10),White,Ink,27,10,12);
            Add(settings,Topline("外观与位置","DISPLAY",opticLink));
            var glass=Switch("灵动岛液态玻璃",frosted,v=>{
                p.IslandGlass=v;
                if(v&&!p.Liquid)p.Liquid=true;
                ApplyOptics();Navigate(10,true);
            });
            var opticalState=T("",12,Muted);
            Watch(delegate{
                opticalState.Text=!frosted?"":!p.IslandOn?"预览":p.Refraction==0?"折射强度为零":
                    island!=null&&island.HasLive?"实时折射":p.LiveGlass?"兼容材质":"壁纸折射";
            });
            Add(settings,SettingRow("液态玻璃",Row(opticalState,Pad(glass,12)),null,36));
            Action<string,int,int,int,int,string,Action<int>> slider=(name,value,min,max,step,unit,set)=>{
                var control=Slide(value,min,max,step,unit,v=>{set(v);ConfigureIsland();},177);
                AutomationProperties.SetName(((StackPanel)control).Children[0],name);
                Add(settings,SettingRow(name,control,null,36));
            };
            slider("顶部间距",p.IslandInset,0,120,1," px",v=>p.IslandInset=v);
            slider("显示大小",p.IslandScale,75,150,5," %",v=>{
                p.IslandScale=v;stage.Width=IslandFace.W*v/100d;stage.Height=IslandFace.H*v/100d;
            });
            if(frosted){
                slider("底色浓度",p.IslandTint,0,100,1," %",v=>p.IslandTint=v);
                slider("磨砂程度",p.IslandBlur,0,100,1," %",v=>p.IslandBlur=v);
            }else slider("底色浓度",p.IslandOpacity,50,100,1," %",v=>p.IslandOpacity=v);
            slider("等高线强度",p.IslandContours,0,100,1," %",v=>p.IslandContours=v);
            Add(settings,SettingRow("全屏时隐藏",Switch("全屏时隐藏灵动岛",p.IslandHideFull,v=>{
                p.IslandHideFull=v;Changed();ConfigureIsland();
            }),"主屏全屏播放视频或游戏时自动收起。",54));
            Add(list,Line());
            var musicLink=Btn("歌词设置",()=>Navigate(18),White,Ink,30,10);
            AutomationProperties.SetName(musicLink,"歌词设置");
            Add(list,SettingRow("网易云音乐",musicLink,p.IslandLyrics?"播放时在岛下方显示同步歌词":"同步歌词已关闭",58));
            Add(list,Pad(T("鼠标可穿透灵动岛。每台外设各占一个轮播时段。",12,Muted),0,6));
            Add(columns,SectionPanel("playlist",list,14));Add(columns,SectionPanel("island",settings,14),2);
            Add(wrap,Pad(columns,0,12));
            int previous=-1,length=-1;
            islandHighlight=(key,devices)=>{
                string category=IslandReading.Category(key);
                int n=islandPlaylist.Length;
                int pos=Array.IndexOf(islandPlaylist,key);
                if(pos!=previous||n!=length){
                    dots.Children.Clear();
                    for(int i=0;i<n;i++)Add(dots,Pad(Box(i==pos?Yellow:B("#ABFFFFFF"),null,3,i==pos?24:10),2,0,2));
                    previous=pos;length=n;
                }
                foreach(var entry in indicators)entry.Value.Background=entry.Key==category?Yellow:Ghost;
                counter.Text=(pos+1).ToString("00")+"  /  "+n.ToString("00");
                count.Text="轮播 "+n+" 项";
                if(!p.IslandOn||paused)count.Text="已选 "+p.IslandItems.Count+" 类";
                now.Text=paused?"已暂停":(p.IslandOn?"正在显示":"预览")+"   /   "+IslandReading.Names[Array.IndexOf(IslandReading.Keys,category)];
                if(weatherLink!=null){
                    var tip=Weather.Tooltip;
                    var city=(Weather.City??"").Trim();
                    if(city.Length>0){
                        if(string.IsNullOrWhiteSpace(tip))tip=city+"  "+Weather.ShortText;
                        else if(!tip.Contains(city))tip=city+"\n"+tip;
                    }else if(string.IsNullOrWhiteSpace(tip))tip="打开天气设置选择城市";
                    placeText.Text=city.Length>0?"地点 · "+city:IslandReading.Descriptions[Array.IndexOf(IslandReading.Keys,"weather")];
                    placeText.ToolTip=tip;
                    weatherLink.ToolTip=tip;
                    islandPreview.ToolTip=key=="weather"&&!paused?tip:null;
                }
                if(batteryText!=null)batteryText.Text=islandPower.HasBattery?IslandReading.Descriptions[3]:
                    p.IslandItems.Count==1&&p.IslandItems.Contains("battery")?islandPower.Status:islandPower.Status+"，轮播时跳过";
                if(peripheralText!=null){
                    int total=devices.Count;
                    peripheralText.Text=total==0?(key=="peripherals"?"暂无读数":"无读数时跳过"):
                        total+" 台 · "+(total==1?"电量与状态":"逐台轮播");
                    peripheralText.ToolTip=total==0?"连接后，选中的外设会自动加入轮播。":
                        string.Join("\n",devices.Select(d=>d.Name+"  "+d.Readout+(d.Wired?"  有线":d.Charging==true?"  充电中":"")));
                    if(category=="peripherals"&&!paused)islandPreview.ToolTip=peripheralText.ToolTip;
                }
                prev.IsEnabled=next.IsEnabled=n>1&&!paused;
            };
            ConfigureIsland();
            return wrap;
        }
    }
}
