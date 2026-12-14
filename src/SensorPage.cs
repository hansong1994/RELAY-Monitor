using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;
using Forms=System.Windows.Forms;

namespace Relay
{
    internal partial class Main
    {
        bool startingSensors;
        string sensorMessage="";
        DateTime sensorMessageUntil;
        async void ConfigureSensors(bool remove){
            if(closing||test||startingSensors)return;
            if(remove&&MessageBox.Show(this,"移除这台电脑上的 RELAY 测温服务？其他账户也将无法使用此组件。共享的 PawnIO 驱动会保留。","移除后台测温",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
            startingSensors=true;
            sensorMessage="请确认 Windows 管理员提示。";RefreshUI();
            if(remove)sensors.Client.Enable(false);
            try{
                int code=await Task.Run(()=>SensorBundle.Configure(remove));
                if(code==0||code==11||code==12){
                    p.SensorLink=!remove;
                    sensorMessage=remove?"测温服务已移除":
                        code==11?"服务已安装，请检查 PawnIO 驱动。":
                        code==12?"已启用。请从旧版托盘手动退出 LibreHardwareMonitor。":"已启用，今后会随 RELAY 自动启停。";
                }else sensorMessage=code==1223?"已取消授权，未更改设置。":
                    code==21?"检测到目录或服务冲突，未覆盖原文件。":"操作未完成，错误码 "+code;
            }catch(Exception){sensorMessage="无法配置后台测温，请检查系统权限或磁盘空间。";}
            finally{startingSensors=false;}
            if(closing)return;
            sensors.Client.Enable(p.SensorLink);Changed();
            sensorMessageUntil=DateTime.Now.AddSeconds(12);
            if(!IsVisible&&tray!=null)tray.ShowBalloonTip(4500,"RELAY  /  温度传感器",sensorMessage,Forms.ToolTipIcon.Info);
            if(IsVisible){if(page==8)Navigate(8,true);Notify(sensorMessage);}
            Read();
        }
        string SensorText(string key,string fallback){
            string text;return current.Info.TryGetValue(key,out text)&&!String.IsNullOrWhiteSpace(text)?text:fallback;
        }
        FrameworkElement TemperatureCard(bool cpu){
            var panel=Stack();
            string key=cpu?"cpuTemp":"gpuTemp";
            var head=GridOf("* a");head.Height=32;
            Add(head,Row(DeviceIcon(cpu?0:1,Ink),T(cpu?"处理器":"图形处理器",16,Ink,true)));
            var kind=T("",13,Muted,true);Add(head,kind,1);Add(panel,head);
            var name=T("",14,Ink,true);Add(panel,Pad(name,0,9));
            var main=GridOf("a *");main.Height=68;
            var value=T("",36,Ink,true,Din);
            Add(main,value);
            var side=Stack();side.VerticalAlignment=V.Center;side.HorizontalAlignment=H.Right;
            var load=T("",13,Muted);var extra=T("",13,Muted);
            load.HorizontalAlignment=extra.HorizontalAlignment=H.Right;
            Add(side,load);Add(side,Pad(extra,0,4));Add(main,Pad(side,8),1);
            Add(panel,main);Add(panel,Line());
            var source=T("",13,Muted);Add(panel,Pad(source,0,11));
            Watch(delegate{
                bool valid=!double.IsNaN(Num(key));
                kind.Text=cpu?"CPU":SensorText("gpuKind","识别中");
                name.Text=SensorText(cpu?"cpu":"gpu","正在识别设备…");name.ToolTip=name.Text;
                value.Text=Val(key);value.Foreground=valid?Ink:Muted;
                load.Text="占用率   "+Val(cpu?"cpu":"gpu");
                extra.Text=cpu?"封装功耗   "+Val("cpuPower"):"已用共享显存   "+Val("gpuShared");
                string origin=cpu?SensorText("cpuTempSource",Info("sensors")):SensorText("gpuTempSource",Info("gpuSource"));
                source.Text=paused?"采样已暂停":valid?"测温来源   "+origin:cpu?"NA   /   未取得有效 CPU 温度":"NA   /   当前显卡未返回独立温度";
                source.ToolTip=source.Text;
            });
            return PanelOf(panel,false,17);
        }
        FrameworkElement SensorPage(){
            var wrap=Pad(Stack(),24,0,24,18);
            var buttons=Row(ActionBtn("\uE9E9","总览指标",()=>OpenMetrics(0)),Pad(BackButton(),8));
            Add(wrap,PageHeading("测温与显卡","SENSORS",buttons));
            var hero=GridOf("* a");hero.MinHeight=124;
            var intro=Stack();intro.VerticalAlignment=V.Center;
            var title=T("",19,White,true);
            Add(intro,Row(Box(Yellow,null,19,5),Pad(title,10),Pad(T("LHM   /   0.9.6",12,Yellow,true,Mono),13,3)));
            bool installed=SensorClient.Installed;
            var detail=T(installed?"按需启动，本机直连。退出最后一个 RELAY 后，组件会自动停止。":
                "首次配置需管理员确认。将安装按需启动的测温服务，缺少 PawnIO 时会打开驱动安装器。",13,White);
            detail.TextWrapping=TextWrapping.Wrap;Add(intro,Pad(detail,0,10));
            var statusLine=T("",13,White);statusLine.TextWrapping=TextWrapping.Wrap;
            Add(intro,Pad(statusLine,0,5));Add(hero,Pad(intro,21,15,12,15));
            string action=installed?(p.SensorLink?"停止测温":"恢复测温"):"启用后台测温";
            var launch=ActionBtn(installed&&p.SensorLink?"\uE71A":"\uE768",action,delegate{
                if(!installed){ConfigureSensors(false);return;}
                p.SensorLink=!p.SensorLink;
                if(!test)sensors.Client.Enable(p.SensorLink);
                sensorMessageUntil=DateTime.MinValue;Changed();Navigate(8,true);Read();
            },true);launch.Height=36;launch.MinWidth=132;
            AutomationProperties.SetName(launch,action);
            var commands=Stack();commands.VerticalAlignment=V.Center;
            Add(commands,launch);
            Add(commands,Pad(Btn("收起到桌面",Hide,B("#34383B"),White,31,16),0,6));
            Add(hero,Pad(commands,8,14,20,14),1);
            var kit=Box(Dark,hero);Add(wrap,kit);
            var cards=GridOf("* 14 *");Add(cards,TemperatureCard(true));Add(cards,TemperatureCard(false),2);
            Add(wrap,Pad(cards,0,14));
            var info=Stack();
            var remove=Btn("移除测温服务",()=>ConfigureSensors(true),Ice);
            remove.Visibility=installed?Visibility.Visible:Visibility.Collapsed;
            Add(info,Topline("设备与诊断","DIAGNOSTICS",remove));
            var list=T("",13,Ink,true);list.TextWrapping=TextWrapping.Wrap;Add(info,Pad(list,0,3,0,9));
            var provider=T("",13,Muted);provider.TextWrapping=TextWrapping.Wrap;Add(info,Pad(provider,0,0,0,10));
            Add(info,Line());
            var explanation=T("双显卡优先监测独显。核显可能只提供负载和共享显存。温度不可用时显示 NA。",13,Muted);
            explanation.TextWrapping=TextWrapping.Wrap;Add(info,Pad(explanation,0,10));
            var privacy=T("后台测温通过本机只读通道传输，不写入每日传感器日志。托盘仅显示 RELAY 图标。",12,Muted);
            privacy.TextWrapping=TextWrapping.Wrap;Add(info,Pad(privacy,0,6,0,6));
            Add(wrap,Pad(PanelOf(info,false,15),0,14));
            var footer=GridOf("* a");footer.Height=54;
            Add(footer,T("关闭面板后仍在后台监测。要结束测温，请从托盘菜单退出 RELAY。",12,Muted));
            Add(footer,Btn("打开配置目录  ↗",delegate{Save();OpenLink(Prefs.Folder);},Ice),1);Add(wrap,footer);
            Watch(delegate{
                bool running=installed&&p.SensorLink&&sensors.Client.Current!=null;
                title.Text=startingSensors?"正在配置测温":!installed?"启用硬件测温":!p.SensorLink?"后台测温已停止":running?"后台测温运行中":"正在连接测温服务";
                launch.IsEnabled=remove.IsEnabled=!startingSensors;
                string diagnostic=!installed?"启用后随 RELAY 自动启动，日常使用无需重复授权。":
                    !p.SensorLink?"只显示系统或已运行的外部传感器提供的数据。":running?SensorText("sensorStatus","已连接，正在读取温度…"):"等待组件上报数据…";
                statusLine.Text=startingSensors||DateTime.Now<sensorMessageUntil?sensorMessage:diagnostic;
                list.Text="显卡    "+SensorText("gpuAdapters",SensorText("gpu","正在检测显卡…"));
                provider.Text="图形接口    "+Info("gpuSource")+"      /      传感器    "+SensorText("sensors",running?"正在检测":"未连接");
                if(running&&double.IsNaN(Num("cpuTemp")))
                    provider.Text+="    ·    请检查 PawnIO 驱动或设备支持情况";
            });
            return wrap;
        }
    }
}
