using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using H=System.Windows.HorizontalAlignment;

namespace Relay
{
    internal partial class Main
    {
        FrameworkElement Choices(){
            int owner=metricOwner;
            string target=owner==12?"桌面工具":owner==4?"任务栏":"总览";
            var selected=owner==12?p.MiniItems:owner==4?p.Bar:p.Panel;
            var wrap=Pad(Stack(),24,0,24,18);
            var back=ActionBtn("\uE72B","返回",BackFromMetrics,true);
            AutomationProperties.SetName(back,"返回");
            var count=T("",21,Ink,true,Din);
            Watch(()=>count.Text=selected.Count.ToString());
            var summary=Row(T("已选",13,Muted,true),Pad(count,8),Pad(T("/  "+Metric.All.Length+" 项",13,Muted),6,2),Pad(back,22));
            Add(wrap,PageHeading(target+" · 显示指标","METRICS",summary));

            var tools=GridOf("* a");
            var presets=Row(T("预设",13,Ink,true));
            string[] names=owner==12?new[]{"默认","精简","任务栏同款","清空"}:
                owner==4?new[]{"默认","负载","网速","清空"}:
                new[]{"默认面板","精简面板","显示全部可用项","清空面板"};
            for(int i=0;i<names.Length;i++){
                int mode=i;
                var button=Btn(names[i],delegate{
                    if(owner!=12){Preset(mode,owner==4);return;}
                    p.MiniItems=mode==0?new Prefs().MiniItems:mode==1?
                        new List<string>{"cpu","gpu","ram","down","up"}:mode==2?Prefs.Defaults(true):new List<string>();
                    Changed();UpdateMini();Navigate(3,true);
                },Ice);
                AutomationProperties.SetName(button,names[i]);
                if(owner==12&&mode==2)
                    button.ToolTip="CPU 和 GPU 的占用率与温度、下载与上传速度、内存和最忙磁盘。仅更改桌面工具的指标。";
                Add(presets,Pad(button,i==0?12:6));
            }
            Add(tools,presets);
            if(owner==0){
                var rank=Switch("在总览显示进程排行",p.Rank,v=>{p.Rank=v;Changed();});
                Add(tools,Row(T("显示进程排行",13,Ink,true),Pad(rank,10)),1);
            }else{
                string note=owner==12?(!p.MiniOn?"桌面工具已隐藏，选择仍会保存":p.MiniCompact?"横向数据条会将相关指标配成两行":"按选择顺序显示"):
                    (p.BarOn?"可在任务栏设置中调整顺序":"任务栏数据已隐藏，选择仍会保存");
                Add(tools,T(note,13,Muted),1);
            }
            Add(wrap,Pad(tools,0,0,0,14));

            var filters=new UniformGrid{Rows=1,Columns=Metric.Groups.Length+1};
            for(int i=-1;i<Metric.Groups.Length;i++){
                int filter=i;
                bool active=filter==selectGroup;
                var choice=Btn(i<0?"全部项目":Metric.Groups[i],delegate{
                    if(selectGroup==filter)return;
                    selectGroup=filter;Navigate(3);
                },active?Ink:Ice,active?White:Ink,38,4);
                Add(filters,Pad(choice,0,0,i==Metric.Groups.Length-1?0:3));
            }
            Add(wrap,Pad(filters,0,0,0,12));

            var grid=GridOf("* 14 *");
            var columns=new[]{Stack(),Stack()};
            Add(grid,columns[0]);Add(grid,columns[1],2);
            int[] heights={0,0};
            for(int i=0;i<Metric.Groups.Length;i++){
                if(selectGroup>=0&&i!=selectGroup)continue;
                var list=Metric.All.Where(m=>m.Group==i).ToArray();
                if(selectGroup>=0){
                    int split=(list.Length+1)/2;
                    Add(columns[0],MetricBlock(i,list.Take(split),owner,target,selected));
                    if(list.Length>split)Add(columns[1],MetricBlock(i,list.Skip(split),owner,target,selected));
                }else{
                    int col=heights[0]<=heights[1]?0:1;
                    Add(columns[col],Pad(MetricBlock(i,list,owner,target,selected),0,0,0,14));
                    heights[col]+=list.Length+2;
                }
            }
            Add(wrap,grid);
            Add(wrap,Pad(T("未读到的温度显示为 NA，其他缺失读数显示为 —。",12,Muted),0,8));
            return wrap;
        }

        FrameworkElement MetricBlock(int groupIndex,IEnumerable<Metric> metrics,int owner,string target,List<string> selected){
            var stack=Stack();
            var header=GridOf("* a 48");header.Height=38;
            Add(header,Row(DeviceIcon(groupIndex,Ink),T(Metric.Groups[groupIndex],15,Ink,true),
                Pad(T(Metric.Codes[groupIndex],12,Muted,true,Mono),10,2)));
            Add(header,Pad(T("当前读数",12,Muted,true),0,0,14),1);
            var show=T("显示",12,Muted,true);show.HorizontalAlignment=H.Center;Add(header,show,2);
            Add(stack,header);
            foreach(var m in metrics){
                Add(stack,Box(B("#25404040"),null,1));
                var line=GridOf("* a 48");line.Height=38;
                var title=T(m.Name,13,Ink);
                title.ToolTip=m.Key=="uptime"&&owner==0?"启用总览插画时显示在插画下方，否则归入系统状态。":
                    m.Key=="busyDisk"?"每秒比较本地磁盘活动时间，显示最忙的盘符和百分比。":
                    m.Key=="active"?"所有物理磁盘的平均读写活动时间百分比。":m.Name;
                Add(line,title);
                var reading=T("",15,Muted,false,Din);
                Add(line,Pad(reading,6,0,14),1);
                Watch(()=>reading.Text=m.Text(current));
                var toggle=Switch(m.Name+"  /  "+target,selected.Contains(m.Key),v=>{
                    if(owner==4)SetBarItem(m.Key,v);
                    else SetIncluded(selected,m.Key,v);
                    Changed();
                    if(owner==4)ConfigureBar();
                    else if(owner==12)UpdateMini();
                    RefreshUI();
                });
                toggle.HorizontalAlignment=H.Center;
                Add(line,toggle,2);Add(stack,line);
            }
            return PanelOf(stack,false,13);
        }
    }
}
