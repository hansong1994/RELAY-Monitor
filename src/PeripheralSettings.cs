using System;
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
        const string PowerColumns="* 184 86 85 85 85";
        static UIElement BatteryMark(PeripheralBattery d)
        {
            string outline;
            switch(d.Kind)
            {
                case "headset":outline="M3,14V11A9,9 0 0 1 21,11V15 M3,12H7V20H5Q3,20 3,18Z M21,12H17V20H19Q21,20 21,18Z M17,20L14,22H11";break;
                case "mouse":outline="M5,9A7,7 0 0 1 19,9V15A7,7 0 0 1 5,15Z M12,2V10 M5,10H19";break;
                case "tablet":outline="M2,5H22V19H2Z M6,6V19 M11,15L18,8";break;
                case "keyboard":outline="M2,5H22V19H2Z M5,9H7 M9,9H11 M13,9H15 M17,9H19 M5,12H7 M9,12H11 M13,12H15 M17,12H19 M8,15H16";break;
                case "phone":outline="M6,2H18V22H6Z M10,19H14";break;
                default:outline="M2,6H19V18H2Z M22,10V14 M6,12H15";
                    break;
            }
            return new System.Windows.Shapes.Path{Data=Geometry.Parse(outline),StrokeThickness=1.7,Stroke=Ink,
                Width=24,Height=24,HorizontalAlignment=H.Center,VerticalAlignment=V.Center,StrokeLineJoin=PenLineJoin.Round};
        }

        FrameworkElement PeripheralSettings()
        {
            var wrap=Pad(Stack(),24,0,24,24);
            var scan=ActionBtn("\uE72C","立即刷新",ScanPeripherals,true);
            AutomationProperties.SetName(scan,"立即刷新外设电量");
            Add(wrap,PageHeading("外设电量","PERIPHERALS",Row(scan,Pad(BackButton(peripheralReturn),9))));
            var top=GridOf("a * a"); top.Height=57;
            var master=Switch("监测外设电量",p.PeripheralEnabled,on=>{
                p.PeripheralEnabled=on;peripheralEpoch++;
                if(!on){peripherals.Clear();peripheralUpdated=default(DateTime);}
                SetPeripheralTimer();
                if(on)ScanPeripherals();
                Changed(); ApplyPeripheralChanges(true);
            });
            Add(top,Row(T("监测外设电量",15,Ink,true),Pad(master,14)));
            var statusLine=T("",13,Muted);Add(top,Pad(statusLine,20,0,6),1);
            Watch(delegate{
                scan.IsEnabled=p.PeripheralEnabled&&!peripheralBusy&&!paused;
                statusLine.Text=!p.PeripheralEnabled?"已停止读取":paused?"已暂停":
                    peripheralUpdated==default(DateTime)?"正在检测设备…":
                    peripherals.Count(b=>b.Valid)+" 台有读数    /    "+peripheralUpdated.ToString("HH:mm:ss")+" 更新";
            });
            var intervals=new[]{2,5,10,30};
            var settings=Options(intervals.Select(i=>i+" 秒").ToArray(),Array.IndexOf(intervals,p.PeripheralSeconds),i=>{
                p.PeripheralSeconds=intervals[i];SetPeripheralTimer();Changed();Navigate(19,true);
            });
            Add(top,Row(T("刷新间隔",13,Muted,true),Pad(settings,10)),2);
            Add(wrap,PanelOf(Pad(top,16,0,16),false,0));

            var table=Stack();
            var header=GridOf(PowerColumns); header.Height=62;
            Add(header,Row(Box(Yellow,null,17,4),Pad(T("已检测设备",15,Ink,true),10)));
            Add(header,T("剩余电量",13,Muted,true),1);
            Add(header,T("状态",13,Muted,true),2);
            string[] positions={"桌面 MINI","任务栏","灵动岛"};
            bool[] enabled={p.PeripheralMini,p.PeripheralBar,p.IslandItems.Contains("peripherals")};
            for(int col=0;col<3;col++)
            {
                int i=col;
                var toggle=Switch(positions[i]+"显示外设电量",enabled[i],on=>{
                    if(i==0)p.PeripheralMini=on;
                    if(i==1)p.PeripheralBar=on;
                    if(i==2)
                    {
                        if(!on && p.IslandItems.Count==1)
                        {
                            Notify("请先为灵动岛选择另一项轮播内容"); Navigate(19,true);return;
                        }
                        p.IslandItems=p.IslandOrder.Where(k=>k=="peripherals"?on:p.IslandItems.Contains(k)).ToList();
                    }
                    Changed(); ApplyPeripheralChanges(true);
                });
                toggle.HorizontalAlignment=H.Center;
                var title=Stack();title.VerticalAlignment=V.Center;
                Add(title,Pad(T(positions[i],12,Ink,true),0,0,0,4)).HorizontalAlignment=H.Center;
                Add(title,toggle);
                Add(header,title,3+i);
            }
            Add(table,header);
            if(peripherals.Count==0)
            {
                Add(table,Line());
                var empty=Stack();empty.Height=132;empty.VerticalAlignment=V.Center;
                var line=T(p.PeripheralEnabled?"等待支持电量上报的设备":"外设电量监测已关闭",16,Ink,true);
                Add(empty,Pad(line,0,36,0,8)).HorizontalAlignment=H.Center;
                var detail=T(p.PeripheralEnabled?"请唤醒无线外设，确认连接后点击「立即刷新」。":"重新开启后会沿用各设备的显示位置。",13,Muted);
                Add(empty,detail).HorizontalAlignment=H.Center;
                Add(table,empty);
            }
            foreach(var item in peripherals)
            {
                var device=item;
                Add(table,Line());
                var row=GridOf(PowerColumns);row.Height=85;
                var identity=GridOf("46 *");
                identity.ToolTip=device.Name+"    /    "+device.Source;
                Add(identity,Box(device.Valid?Yellow:Soft,BatteryMark(device),42,42)).HorizontalAlignment=H.Left;
                var names=Stack();names.VerticalAlignment=V.Center;
                var name=T(device.Name,15,Ink,true);name.ToolTip=device.Name;
                Add(names,name);Add(names,Pad(T(device.Label+"    /    "+device.Source,12,Muted),0,5));
                Add(identity,Pad(names,9,0,12),1);Add(row,identity);
                var value=T("",20,Ink,true,Din);
                var cells=Row();
                var bars=new Border[12];
                for(int j=0;j<bars.Length;j++)bars[j]=Add(cells,Pad(Box(Rule,null,12,7),0,0,2));
                Add(row,Row(cells,Pad(value,12)),1);
                var state=T("",13,Ink,true);
                Add(row,state,2);
                Watch(delegate{
                    var d=peripherals.FirstOrDefault(b=>b.Key==device.Key);
                    if(d==null)return;
                    value.Text=d.Readout;
                    state.Text=d.State;
                    state.Foreground=!d.Valid?Muted:d.Charging==true?B("#117555"):d.Percent<=20?AlarmRed:Ink;
                    for(int j=0;j<bars.Length;j++)
                        bars[j].Background=j*100<d.Percent*bars.Length?state.Foreground:Rule;
                });
                for(int col=0;col<3;col++)
                {
                    int bit=1<<col;
                    var sw=Switch(device.Name+" · "+positions[col],(PeripheralMask(device)&bit)!=0,on=>{
                        int mask=PeripheralMask(device);
                        mask=on?mask|bit:mask&~bit;
                        if(mask==7)p.PeripheralViews.Remove(device.Key);
                        else p.PeripheralViews[device.Key]=mask;
                        Changed(); ApplyPeripheralChanges(false);
                        if(started&&!test&&bit==OnIsland)ConfigureIsland();
                    });
                    sw.HorizontalAlignment=H.Center;
                    sw.IsEnabled=enabled[col];sw.Opacity=enabled[col]?1:.38;
                    Add(row,sw,3+col);
                }
                Add(table,row);
            }
            Add(wrap,Pad(PanelOf(Pad(table,18,4,18,5),false,0),0,14));
            var note=Stack();
            Add(note,Row(Stripes(30,10,Yellow),Pad(T("显示规则",14,Ink,true),10)));
            string hint="表头开关控制整列，设备行可单独设置。灵动岛每次轮播一台设备。⚡ 表示正在充电。";
            if(!p.MiniOn||!p.BarOn||!p.IslandOn)hint+=" 请在设置中心开启对应工具。";
            var help=T(hint,13,Muted);help.TextWrapping=TextWrapping.Wrap;Add(note,Pad(help,0,9));
            string explanation=peripherals.Any(b=>b.Kind=="tablet"&&!b.Valid)?
                "数位板有线连接时显示「—」。蓝牙设备在 Windows 提供电量后自动显示百分比。":
                "支持 ROG DELTA II、兼容的 ROG OMNI 鼠标和 Windows 已上报电量的蓝牙设备。休眠或断开时会跳过。";
            var detailLine=T(explanation,13,Muted);detailLine.TextWrapping=TextWrapping.Wrap;Add(note,Pad(detailLine,0,6));
            Add(wrap,Pad(PanelOf(note,false,16),0,14));
            return wrap;
        }
    }
}
