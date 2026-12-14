using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;
namespace Relay
{
    internal partial class Main
    {
        FrameworkElement PageHeading(string title,string english,UIElement right=null){
            var g=GridOf("* a");g.Height=74;
            Add(g,Row(Box(Yellow,null,22,6),Pad(T(title,23,Ink,true),12),Pad(T(english,12,Muted,true,Mono),14,5)));
            if(right!=null)Add(g,right,1);
            return g;
        }
        FrameworkElement DetailPage(){
            var wrap=Pad(Stack(),24,0,24,22);
            var tools=Row(Period(),Pad(ActionBtn(paused?"\uE768":"\uE769",paused?"继续":"暂停",TogglePause),10),Pad(ActionBtn("\uE896","导出 CSV",ExportData,true),8));
            Add(wrap,PageHeading("资源详情","RESOURCES",tools));
            var groups=new UniformGrid{Rows=1,Columns=6};
            for(int i=0;i<6;i++){
                int n=i;
                var brush=i==group?White:Ink;
                var ico=DeviceIcon(i,brush);
                var btn=Btn(Row(ico,T(Metric.Groups[i],14,brush,true)),delegate{
                    group=n;detail=Metric.All.First(m=>m.Group==n).Key;Navigate(1);
                },i==group?Ink:Ice,brush,43,6);
                Add(groups,Pad(btn,0,0,i==5?0:3));
            }
            Add(wrap,groups);
            var selected=Metric.Index[detail];
            var plot=Stack();
            var info=T("",13,Muted);Watch(()=>info.Text=GroupLabel(group));
            var headline=GridOf("a * a");headline.Height=43;
            Add(headline,Pad(T(selected.Name,18,Ink,true),0,0,17));
            Add(headline,info,1);
            var add=Btn(p.Panel.Contains(detail)?"从总览移除":"添加到总览",delegate{
                SetIncluded(p.Panel,detail,!p.Panel.Contains(detail));Changed();Navigate(1,true);
            },Soft);
            Add(headline,Pad(add,15),2);Add(plot,headline);
            var stat=GridOf("* * * *");
            string[] captions={"当前","平均","最低","最高"};TextBlock[] vals=new TextBlock[4];
            for(int i=0;i<4;i++){
                vals[i]=T("—",i==0?25:21,Ink,true,Din);
                var cell=GridOf("a *");
                Add(cell,Pad(T(captions[i],12,Muted),0,0,13));Add(cell,vals[i],1);
                Add(stat,cell,i);
            }
            Add(plot,Pad(stat,0,10,0,10));
            var chart=new Wave{Primary=selected,Range=p.Range,Log=history,Height=177,Large=true};
            Add(plot,chart);
            Watch(delegate{
                chart.InvalidateVisual();vals[0].Text=Val(detail);
                var values=history.Rows.Skip(history.First(p.Range)).Select(r=>Metric.Value(r.Data,detail)).Where(v=>!double.IsNaN(v)).ToArray();
                vals[1].Text=values.Length==0?selected.Missing:selected.Format(values.Average());
                vals[2].Text=values.Length==0?selected.Missing:selected.Format(values.Min());
                vals[3].Text=values.Length==0?selected.Missing:selected.Format(values.Max());
            });
            Add(wrap,Pad(PanelOf(plot,false,16),0,12));
            Add(wrap,Topline("切换指标","METRICS",T("点击指标查看曲线    /    温度未提供时显示 NA",12,Muted)));
            var metrics=new UniformGrid{Columns=4};
            foreach(var m in Metric.All.Where(a=>a.Group==group)){
                var line=GridOf("* a");
                var label=T(m.Name,13,Ink);var value=T("",15,Ink,true,Din);
                Add(line,label);Add(line,Pad(value,5,1),1);
                Watch(()=>value.Text=m.Text(current));
                var button=Btn(line,()=>{detail=m.Key;Navigate(1,true);},m==selected?Yellow:Ice,Ink,42,12);
                button.HorizontalContentAlignment=H.Stretch;
                Add(metrics,Pad(button,0,0,6,6));
            }
            Add(wrap,Pad(metrics,0,0,-6));
            if(group==0){
                var cores=new UniformGrid{Columns=8};
                Add(wrap,Topline("逻辑处理器","CPU THREADS",T("每个方格显示一个逻辑处理器的负载",12,Muted)));
                Add(wrap,Pad(cores,0,0,-6));
                Watch(delegate{
                    if(current.Cores.Length!=cores.Children.Count){
                        cores.Children.Clear();
                        for(int j=0;j<current.Cores.Length;j++){
                            var grid=GridOf("a *");grid.Height=34;
                            Add(grid,Pad(T(j.ToString("00"),12,Muted,false,Mono),10));
                            var n=T("",13,Ink,true,Din);n.HorizontalAlignment=H.Right;Add(grid,Pad(n,0,2,10),1);
                            Add(cores,Pad(Box(Ice,grid),0,0,6,5));
                        }
                    }
                    for(int i=0;i<cores.Children.Count;i++){
                        var cell=(Border)cores.Children[i];var n=(TextBlock)((Grid)cell.Child).Children[1];
                        double cpu=current.Cores[i];
                        n.Text=double.IsNaN(cpu)?"—":cpu.ToString("0")+" %";
                        cell.Background=double.IsNaN(cpu)?Ice:new SolidColorBrush(Color.FromArgb(188,255,(byte)(255-cpu*.38),(byte)(242-2.4*cpu)));
                    }
                });
            }
            if(group==4){
                Add(wrap,Topline("本地卷","VOLUMES"));
                var drives=Stack();Add(wrap,drives);
                Watch(delegate{
                    drives.Children.Clear();
                    foreach(var d in current.Drives){
                        var grid=GridOf("196 * 260 78");grid.Height=42;
                        Add(grid,Pad(T(d.Name+"    "+d.Label,14,Ink,true),14,0,10));
                        double ratio=d.Total>0?d.Used/d.Total:0;
                        var meter=GridOf("*");meter.Height=7;meter.Background=Rule;
                        meter.ColumnDefinitions[0].Width=new GridLength(ratio,GridUnitType.Star);
                        meter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(Math.Max(0,1-ratio),GridUnitType.Star)});
                        Add(meter,Box(ratio>.9?AlarmRed:Ink));Add(grid,meter,1);
                        Add(grid,Pad(T(d.Used.ToString("0.0")+" / "+d.Total.ToString("0.0")+" GiB",14,Ink,false,Din),24),2);
                        Add(grid,T(ratio.ToString("P1"),14,Ink,true,Din),3);
                        Add(drives,Pad(Box(Ice,grid),0,0,0,4));
                    }
                });
            }
            if(group==3||group==5||group==1){
                var note=T("",13,Muted);
                Watch(delegate{note.Text=group==3?"活动网卡    "+Info("net")+"    ·    累计值来自网卡计数器，重连或重启后可能重置。":
                    group==1?"已识别    "+Info("gpuAdapters")+"    ·    详情见设置中的「测温与显卡」。":
                    "硬件传感器    "+Info("sensors")+"    ·    主板温度需要兼容的硬件监视器提供 WMI 数据。";});
                Add(wrap,Pad(note,1,15));
            }
            return wrap;
        }
    }
}
