using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Documents;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        bool byRam;
        Border PanelOf(UIElement content,bool dark=false,double insets=18){
            return new Border{Background=dark?Smoke:Ice,Child=content,Padding=new Thickness(insets),
                BorderBrush=dark?B("#26FFFFFF"):B("#A9FFFFFF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3)};
        }
        StackPanel Period(){
            var r=Stack(true);
            foreach(var sec in new[]{60,300,900}){
                int value=sec;
                var b=Btn((sec/60)+" 分钟",()=>{p.Range=value;Changed();Navigate(page,true);},sec==p.Range?Ink:Ice,sec==p.Range?White:Ink,30,12,12);
                Add(r,b);
            }
            r.ToolTip="图表时间范围，历史不足时只展示已有样本";
            return r;
        }
        FrameworkElement Hero(ImageBrush preview=null){
            Grid g=GridOf("*");g.Height=144;g.ClipToBounds=true;
            var bg=preview??artwork.Banner(p,g);bg.Opacity=.90;
            RenderOptions.SetBitmapScalingMode(g,BitmapScalingMode.HighQuality);
            Add(g,Box(bg));
            var shade=new LinearGradientBrush();
            shade.StartPoint=new Point(0,0);shade.EndPoint=new Point(1,0);
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(175,245,246,246),0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(160,245,246,246),.24));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0,245,246,246),.53));
            Add(g,Box(shade));
            var content=Stack();
            content.VerticalAlignment=V.Center;
            var small=T("  SYS   /   01  ",11,White,true,Mono);
            Add(content,Row(Box(Dark,small,19),Box(Yellow,null,19,6),Pad(T("S Y S T E M   O V E R V I E W",11,Ink,true,Din),10,2)));
            var title=Pad(T("系统总览",33,Ink,true),-1,6,0,8);
            Add(content,title);
            var live=T("",13,Ink,true);var uptime=T("",14,Ink,false,Mono);
            var dot=Box(B("#189D69"),null,8,8);dot.CornerRadius=new CornerRadius(5);
            Watch(delegate{live.Text=paused?"已暂停":failed?"重试中":"运行中";dot.Background=paused||failed?Muted:B("#189D69");uptime.Text=Val("uptime");});
            var activity=Row(dot,Pad(live,7));
            if(p.Panel.Contains("uptime"))Add(activity,Row(Pad(Box(B("#763D4242"),null,13,1),15,0,15),T("已运行",12,Muted),Pad(uptime,7,1)));
            Add(content,activity);
            Add(g,Pad(content,30));
            var tag=Row(Stripes(23,8,Yellow),Pad(T("RELAY   /   01",12,White,true,Mono),9));
            var stamp=Box(B("#AF17191B"),Pad(tag,11,0,11),24);
            stamp.VerticalAlignment=V.Bottom;stamp.HorizontalAlignment=H.Right;
            Add(g,Pad(stamp,0,0,24,14));
            return g;
        }
        FrameworkElement Overview(){
            var g=GridOf("*","a 60 *");
            if(p.ShowBanner)Add(g,Hero());
            var tools=GridOf("* a");
            var l=Row(I("\uE9D9",19),Pad(T("实时监测",16,Ink,true),9),Pad(Period(),18));
            Add(tools,l);
            var pause=ActionBtn(paused?"\uE768":"\uE769",paused?"继续":"暂停",TogglePause);pause.ToolTip="Ctrl + 空格";
            var export=ActionBtn("\uE896","导出 CSV",ExportData);
            export.ToolTip="导出最近 15 分钟内全部采样  ·  Ctrl + E";
            var panel=ActionBtn("\uE9E9","总览指标",()=>OpenMetrics(0));
            Add(tools,Row(pause,Pad(export,8),Pad(panel,8),Pad(ActionBtn("\uE713","工具设置",()=>Navigate(5),true),8)),1);
            Add(g,Pad(tools,24,0,24),0,1);
            var cards=new UniformGrid{Columns=3};
            for(int i=0;i<6;i++){
                var list=Metric.All.Where(m=>m.Group==i&&p.Panel.Contains(m.Key)&&!(m.Key=="uptime"&&p.ShowBanner)).ToList();
                if(list.Count>0)Add(cards,Pad(Tile(i,list),6,0,6,12));
            }
            if(p.Rank)Add(cards,Pad(Ranking(),6,0,6,12));
            if(cards.Children.Count==0){
                var reset=Stack();reset.VerticalAlignment=V.Center;reset.HorizontalAlignment=H.Center;
                Add(reset,T("总览暂无显示项",20,Ink,true));Add(reset,Pad(Btn("选择监测指标",()=>OpenMetrics(0),Yellow),0,18));
                Add(g,reset,0,2);
            }else{
                cards.Columns=Math.Min(cards.Children.Count,3);
                Add(g,Pad(cards,18,0,18,6),0,2);
            }
            return g;
        }
        FrameworkElement Tile(int ix,List<Metric> list){
            bool night=ix==0;
            Brush text=night?White:Ink, sub=night?B("#C6CBCD"):Muted, accent=night?Yellow:Ink;
            var tile=GridOf("*","25 60 * a");tile.MinHeight=197;
            Grid heading=GridOf("* a");
            var tt=Row(DeviceIcon(ix,accent),T(Metric.Groups[ix],16,text,true));
            Add(heading,tt);
            var cap=Row(T(Metric.Codes[ix],12,sub,true,Mono),Pad(I("\uE76C",10,sub),8));
            Add(heading,cap,1);
            var button=Btn(heading,delegate{group=ix;detail=list.First().Key;Navigate(1);},Ghost,text,28,0);
            button.HorizontalContentAlignment=H.Stretch;button.ToolTip="查看"+Metric.Groups[ix]+"详情";
            Add(tile,button);
            var m1=list[0];
            bool pair=list.Count>1&&((list[0].Key=="down"&&list[1].Key=="up")||(list[0].Key=="read"&&list[1].Key=="write"));
            Metric m2=pair?list[1]:null;
            if(pair){
                var nums=GridOf("* *");
                for(int j=0;j<2;j++){
                    var m=list[j];
                    var main=T("",25,Ink,true,Din);
                    var sign=ix==3?I(j==0?"\uE896":"\uE898",16,j==0?Ink:B("#936B00")):T(j==0?"读":"写",14,j==0?Ink:B("#936B00"),true);
                    var stack=Row(sign,Pad(main,6,1));
                    stack.ToolTip=m.Name;
                    var v=new Viewbox{Stretch=Stretch.Uniform, StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=H.Left,Child=stack,MaxHeight=38};
                    Add(nums,Pad(v,0,0,8),j);
                    Watch(delegate{SetNumber(main,m.Text(current),15,Muted);});
                }
                Add(tile,nums,0,1);
            }else{
                var main=T("",42,text,true,Din);
                var grid=GridOf("* a");
                var v=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=H.Left,Child=main,MaxHeight=53};
                Add(grid,v);
                var name=T(m1.Unit=="%"&&new[]{"cpu","gpu","ram"}.Contains(m1.Key)?"占用率":m1.Name,12,sub);
                Add(grid,Pad(name,10,14),1);
                Watch(delegate{SetNumber(main,m1.Text(current),22,night?Yellow:Muted);});
                Add(tile,grid,0,1);
            }
            var wave=new Wave{Log=history,Primary=m1,Secondary=m2,Range=p.Range,Night=night,MinHeight=52};
            Watch(wave.InvalidateVisual);
            wave.Cursor=Cursors.Hand;wave.ToolTip=pair?m1.Name+"  /  "+m2.Name+"    ·    查看详细曲线":m1.Name+"    ·    查看详细曲线";
            wave.MouseLeftButtonUp+=delegate{group=ix;detail=m1.Key;Navigate(1);};
            Add(tile,wave,0,2);
            var rest=list.Skip(pair?2:1).ToList();
            if(rest.Count>0){
                var stats=new UniformGrid{Columns=rest.Count==1?1:2};
                for(int j=0;j<rest.Count;j++){
                    var m=rest[j];
                    var box=GridOf("* a");box.Height=31;
                    var lab=T(m.Name,12,sub);lab.TextTrimming=TextTrimming.None;
                    var num=T("",14,text,true,Din);num.TextTrimming=TextTrimming.None;
                    Watch(delegate{num.Text=m.Text(current);});
                    Add(box,lab);Add(box,Pad(num,4,2),1);
                    box.ToolTip=m.Name+"  ·  查看详情";box.Cursor=Cursors.Hand;
                    box.Background=Ghost;
                    box.MouseLeftButtonUp+=delegate{group=ix;detail=m.Key;Navigate(1);};
                    var limit=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=box};
                    box.MinWidth=110;
                    var outer=GridOf("*");
                    Add(outer,limit);
                    outer.SizeChanged+=delegate{box.MinWidth=Math.Max(110,outer.ActualWidth-1);};
                    var outline=Box(Ghost,Pad(outer,j%2==1?10:0,0,j%2==0&&rest.Count>1?10:0));
                    if(j%2==1){outline.BorderBrush=night?B("#50FFFFFF"):B("#26202020");outline.BorderThickness=new Thickness(1,0,0,0);}
                    Add(stats,outline);
                }
                Add(tile,Pad(stats,0,11),0,3);
            }else{
                var desc=T("",12,sub);
                Watch(delegate{
                    var window=history.Rows.Skip(history.First(p.Range)).Select(r=>Metric.Value(r.Data,m1.Key)).Where(v=>!double.IsNaN(v)).ToArray();
                    desc.Text=window.Length==0?"暂无可用数据":"最低   "+m1.Format(window.Min())+"       /       最高   "+m1.Format(window.Max());
                });
                Add(tile,Pad(desc,0,14,0,6),0,3);
            }
            var panel=PanelOf(tile,night);panel.Padding=new Thickness(18,15,18,11);
            return panel;
        }
        static void SetNumber(TextBlock t,string s,double small,Brush tone){
            if((string)t.Tag==s)return;t.Tag=s;
            var parts=s.Split(' ');t.Inlines.Clear();t.Inlines.Add(new Run(parts[0]));
            if(parts.Length>1)t.Inlines.Add(new Run(" "+string.Join(" ",parts.Skip(1))){FontSize=small,FontWeight=FontWeights.Medium,Foreground=tone});
        }
        string GroupLabel(int g){
            switch(g){
              case 0:return Info("cpu");
              case 1:return Info("gpuKind")+"   ·   "+Info("gpu")+"   ·   "+Info("gpuSource")+"   /   "+Info("driver");
              case 2:return "物理内存   "+Val("ramTotal")+"      /      提交上限   "+Val("commitLimit");
              case 3:return Info("adapter")+"    /    "+Info("ip");
              case 4:return "系统卷  "+Info("drive")+"      /      读写速率统计所有物理盘";
              default:return Info("os")+"   ·   "+Info("power");
            }
        }
        FrameworkElement Ranking(){
            var g=GridOf("*","29 *");g.MinHeight=197;
            var header=GridOf("* a");
            var open=Btn(Row(DeviceIcon(6,Ink),T("进程排行",16,Ink,true),Pad(I("\uE76C",11,Muted),7)),()=>Navigate(2),Ghost,Ink,28,0);
            open.HorizontalContentAlignment=H.Left;Add(header,open);
            var buttons=Row(Btn("CPU",()=>{byRam=false;Navigate(0,true);},byRam?Ghost:Ink,byRam?Muted:White,24,9,12),
                            Btn("内存",()=>{byRam=true;Navigate(0,true);},byRam?Ink:Ghost,byRam?White:Muted,24,9,12));
            Add(header,buttons,1);Add(g,header);
            var rows=new UniformGrid{Rows=5,Columns=1};
            var names=new TextBlock[5];var figures=new TextBlock[5];var strips=new Border[5];
            for(int j=0;j<5;j++){
                var row=GridOf("27 * 88");int index=j;
                var rank=T((j+1).ToString("00"),12,Muted,true,Mono);
                var bg=Box(B("#52E7BD08"),null,5);bg.HorizontalAlignment=H.Left;bg.VerticalAlignment=V.Bottom;
                strips[j]=bg;
                var box=GridOf("*");Add(box,bg);
                names[j]=T("",13,Ink);Add(box,names[j]);
                Add(row,rank);Add(row,Pad(box,0,4,0,5),1);
                figures[j]=T("",14,Ink,true,Din);figures[j].HorizontalAlignment=H.Right;
                Add(row,figures[j],2);
                row.Background=Ghost;row.Cursor=Cursors.Hand;
                row.MouseLeftButtonUp+=delegate{query=names[index].Text;Navigate(2);};
                Add(rows,row);
            }
            Add(g,Pad(rows,0,6),0,1);
            Watch(delegate{
                var top=current.Processes.Where(x=>x.Id!=0).OrderByDescending(x=>byRam?x.Memory:x.Cpu).Take(5).ToArray();
                for(int j=0;j<5;j++){
                    if(j>=top.Length){names[j].Text=figures[j].Text="—";strips[j].Width=0;continue;}
                    names[j].Text=top[j].Name;
                    double val=byRam?top[j].Memory:top[j].Cpu;
                    double maxVal=byRam?top[0].Memory:top[0].Cpu;
                    figures[j].Text=double.IsNaN(val)?"—":val.ToString(byRam?"0":"0.0")+(byRam?" MiB":" %");
                    strips[j].Width=double.IsNaN(val)||!(maxVal>0)?0:Math.Max(0,names[j].ActualWidth*val/maxVal);
                }
            });
            var panel=PanelOf(g);panel.Padding=new Thickness(18,14,18,12);return panel;
        }
    }
}
