using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        // Use the selected artwork, logo colour and live readings, without
        // creating a second widget window or connecting a desktop sampler.
        FrameworkElement WidgetSample(int limit,Action<Action> onMaterial=null,TextBlock summary=null){
            var stack=Stack();stack.Width=Mini.ArtWidth;
            var header=Mini.Preview(artwork.Banner(p,stack,true),p.WidgetPin,logoInk);
            Add(stack,header);
            var textHeader=Box(Dark,Pad(Row(EndfieldLogo(24,logoInk),Pad(T("RELAY",17,White,true,Din),10)),12),36);
            Add(stack,textHeader);
            var fields=Stack();
            var paper=Box(new SolidColorBrush(MiniPaper()));
            var texture=new Contours();
            var area=GridOf("*");area.ClipToBounds=true;
            Add(area,paper);Add(area,texture);Add(area,Pad(fields,13,4,13,5));Add(stack,area);
            var band=p.MiniCompact?Add(area,new Mini.CompactBand()):null;
            // Reserve one of the two tiny settings-hub slots for a performance
            // reading. The larger desktop preview can show additional device rows.
            int slots=limit==Mini.MaxRows?limit+Mini.BatterySlots:limit;
            var numbers=new TextBlock[limit];
            var readings=new Mini.BatteryReadout[slots];
            int lastCount=-1, lastMetrics=-1;
            Action refreshRows=delegate{
                var devices=MiniBatteries();
                if(summary!=null)summary.Text="已选 "+p.MiniItems.Count+" 项"+(devices.Count>0?"  ·  "+devices.Count+" 台外设":"");
                if(band!=null){
                    bool any=p.MiniItems.Count+devices.Count>0;
                    band.Visibility=any?Visibility.Visible:Visibility.Collapsed;
                    fields.Visibility=texture.Visibility=any?Visibility.Collapsed:Visibility.Visible;
                    if(any){
                        int rows=band.Refresh(CompactReadings(devices),p);
                        if(summary!=null&&rows>1)summary.Text+="  ·  共 "+rows+" 行";
                        return;
                    }
                }
                int shown=Math.Min(devices.Count,slots-(p.MiniItems.Count>0?1:0));
                int metrics=Math.Min(p.MiniItems.Count,Math.Min(limit,slots-shown));
                if(lastCount!=shown || lastMetrics!=metrics){
                    lastCount=shown;lastMetrics=metrics;
                    fields.Children.Clear();
                    for(int i=0;i<metrics+shown;i++){
                        if(i>0)Add(fields,Box(B("#38101214"),null,1));
                        if(i<metrics){
                            var row=GridOf("* a");row.Height=34;
                            Add(row,T(Metric.Index[p.MiniItems[i]].Name,14,Ink,true));
                            numbers[i]=Add(row,T("",17,Ink,true,Din),1);
                            Add(fields,row);
                        }else readings[i-metrics]=Add(fields,new Mini.BatteryReadout{Height=34});
                    }
                    if(metrics+shown==0)Add(fields,Pad(T("尚未选择显示指标",14,Muted),6,12,6,12));
                }
                for(int i=0;i<metrics;i++)numbers[i].Text=paused?"已暂停":Val(p.MiniItems[i]);
                for(int i=0;i<shown;i++)readings[i].Refresh(devices[i],paused);
            };
            Watch(refreshRows);
            var frame=Box(Ghost,stack);frame.Width=Mini.ArtWidth;
            frame.CornerRadius=new CornerRadius(14);
            frame.SizeChanged+=delegate{frame.Clip=new RectangleGeometry(new Rect(0,0,frame.ActualWidth,frame.ActualHeight),14,14);};
            Action refresh=delegate{
                header.Visibility=p.WidgetArt?Visibility.Visible:Visibility.Collapsed;
                textHeader.Visibility=p.WidgetArt?Visibility.Collapsed:Visibility.Visible;
                paper.Opacity=.98-.0054*p.WidgetTransparency;
                texture.Opacity=p.MapDensity*.01;
                refreshRows();
            };
            refresh();if(onMaterial!=null)onMaterial(refresh);
            return frame;
        }
        FrameworkElement DesktopSettings(){
            var wrap=Pad(Stack(),24,0,24,16);
            var show=Switch("显示桌面工具",p.MiniOn,ShowMini);
            var buttons=Row(MetricButton(12),Pad(T("显示桌面工具",14,Ink,true),18),Pad(show,10),Pad(BackButton(),18));
            Add(wrap,PageHeading("桌面工具","MINI",buttons));
            var columns=GridOf("* 14 *");Add(wrap,columns);
            var demo=Stack();
            var scene=GridOf("*");scene.Height=386;scene.ClipToBounds=true;
            var sheet=Box(artwork.Cover(false,true));sheet.Margin=new Thickness(-24);
            var blur=new System.Windows.Media.Effects.BlurEffect{Radius=p.WidgetBlur*.16};
            sheet.Effect=blur;Add(scene,sheet);Add(scene,Box(B("#59202529")));
            var caption=GridOf("* a");caption.VerticalAlignment=V.Top;
            Add(caption,Row(Box(Yellow,null,8,8),Pad(T("效果预览",13,White,true),9)));
            var summary=Add(caption,T("",13,White,true),1);
            Add(scene,Pad(caption,16,14,16));
            Action paint=null;
            var tiles=new Mini.ExtraTiles(p,null){VerticalAlignment=V.Top,Margin=new Thickness(0,0,Mini.ExtraTiles.Gap,0)};
            tiles.Configure(MiniPaper());Watch(tiles.Refresh);
            var sample=WidgetSample(Mini.MaxRows,apply=>paint=apply,summary);sample.VerticalAlignment=V.Top;
            var visual=new Viewbox{Child=Row(tiles,sample),Stretch=Stretch.Uniform,
                StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=H.Center,VerticalAlignment=V.Center};
            Add(scene,Pad(visual,21,43,21,19));
            Add(demo,scene);
            var meter=GridOf("* a");meter.Height=48;
            var state=T("",12,Muted);
            Watch(delegate{state.Text=p.MiniOn&&mini!=null?mini.MaterialStatus:p.MiniOn?"桌面工具":"已隐藏，设置仍会保留";state.ToolTip=state.Text;});
            var power=Btn("外设电量  →",()=>OpenPeripherals(12),White,Ink,32,10);
            AutomationProperties.SetName(power,"外设电量");
            Add(meter,state);Add(meter,Row(power,Pad(Btn("编辑显示指标  →",()=>OpenMetrics(12),White,Ink,32,10),8)),1);
            Add(demo,Pad(meter,16,0,16));
            Add(demo,Pad(Line(),16,0,16));
            var hint=T("拖动 MINI、天气卡片顶边或便笺标题。按分辨率、缩放和屏幕排列分别记忆位置，切屏时自动避让。"+
                (p.MiniCompact?"「选择指标 → 任务栏同款」每行最多四列，超出自动换行。":
                "双击 MINI 打开总览，滚轮可翻页。"),13,Muted);
            hint.TextWrapping=TextWrapping.Wrap;hint.LineHeight=22;
            Add(demo,Pad(hint,16,10,16,10));
            var left=Stack();Add(columns,left);Add(left,PanelOf(demo,false,0));
            var widgets=Stack();
            var weather=ActionBtn("\uE753","天气设置",()=>OpenWeatherSettings(12));
            AutomationProperties.SetName(weather,"天气设置");
            Add(widgets,Topline("附加工具","WIDGETS",weather));
            var toggles=GridOf("* 12 * 12 * 12 *");
            Action<string,bool,Action<bool>,int> extra=(name,initial,set,col)=>{
                var toggle=Switch("显示"+name,initial,on=>{
                    set(on);tiles.Configure(MiniPaper());
                    if(mini!=null)mini.SyncExtras();
                    Changed();
                });
                Add(toggles,SettingRow(name,toggle,null,36),col);
            };
            extra("时间",p.MiniClock,v=>p.MiniClock=v,0);
            extra("日期",p.MiniDate,v=>p.MiniDate=v,2);
            extra("天气",p.MiniWeather,v=>p.MiniWeather=v,4);
            extra("便笺",p.MiniNote,v=>p.MiniNote=v,6);
            Add(widgets,toggles);
            var memoHint=T("时间、日期和天气共用一张卡片。便笺点 ＋ 新建，用左右箭头切换，点正文编辑。",12,Muted);
            memoHint.TextWrapping=TextWrapping.Wrap;
            Add(widgets,Pad(memoHint,0,6,0,2));
            Add(left,Pad(PanelOf(widgets,false,15),0,12));
            var tools=Stack();
            var glass=ActionBtn("\uE790","折射设置",()=>OpenOptics(12));
            Add(tools,Topline("窗口外观","MATERIAL",glass));
            var layout=Options(new[]{"纵向曲线","横向数据条"},p.MiniCompact?1:0,i=>{
                bool compact=i==1;
                if(compact==p.MiniCompact)return;
                p.MiniCompact=compact;
                WidgetMaterial();UpdateMini();Changed();Navigate(12,true);
            });
            foreach(Button option in ((StackPanel)layout).Children)
                AutomationProperties.SetName(option,(string)option.Content);
            Add(tools,SettingRow("窗口布局",layout,null,42));
            Action update=delegate{WidgetMaterial();paint();tiles.Configure(MiniPaper());blur.Radius=p.WidgetBlur*.16;Changed();};
            Action<string,int,Action<int>> dial=(name,value,set)=>{
                var control=Slide(value,0,100,1," %",v=>{set(v);update();},168);
                AutomationProperties.SetName(((StackPanel)control).Children[0],name);
                Add(tools,SettingRow(name,control,null,40));
            };
            Add(tools,SettingRow("液态玻璃",Switch("桌面工具液态玻璃",p.Liquid&&p.LiquidWidget,v=>{
                p.LiquidWidget=v;if(v)p.Liquid=true;ApplyOptics();update();
            }),null,40));
            dial("透明度",p.WidgetTransparency,v=>p.WidgetTransparency=v);
            dial("磨砂程度",p.WidgetBlur,v=>p.WidgetBlur=v);
            if(PlatformSupport.IsWindows10)
                Add(tools,Pad(T(Win10FrostHint,12,Muted),0,0,0,5));
            dial("等高线强度",p.MapDensity,v=>p.MapDensity=v);
            Add(tools,Line());
            var gallery=ActionBtn("\uE91B","插画图库",()=>GalleryFor(12));
            Add(tools,Topline("背景插画","ARTWORK",gallery));
            Add(tools,SettingRow("显示顶部插画",Switch("显示桌面工具插画",p.WidgetArt,v=>{p.WidgetArt=v;update();}),
                "与总览共用图片，构图可单独调整。",52));
            Add(tools,SettingRow("Logo 颜色",Btn("设置配色  →",OpenBranding,White),"主面板与桌面工具共用。",52));
            Add(tools,Line());
            Add(tools,Topline("位置与层级","POSITION"));
            var where=Switch("桌面工具置顶",p.WidgetPin,v=>{p.WidgetPin=v;if(mini!=null)mini.SetPin(v);Changed();});
            Watch(()=>where.IsChecked=p.WidgetPin);
            Add(tools,SettingRow("始终置顶",where,"关闭后可按 Win + D 在桌面查看。",56));
            var positions=GridOf("* 8 * 8 *");
            Action<int,string,string,Action> reset=(column,title,tip,run)=>{
                var button=Btn("重置"+title.TrimEnd(),run,B("#16202426"),Ink,34,4);
                button.ToolTip=tip;
                AutomationProperties.SetName(button,"重置"+title+"位置");
                Add(positions,button,column);
            };
            reset(0," MINI ","显示 MINI 并恢复到主屏右上角",()=>{ShowMini(true);ResetDesktopPosition(0);});
            reset(2,"天气卡片","恢复时间、日期和天气卡片的默认位置",()=>ResetDesktopPosition((int)Mini.TileKind.Weather));
            reset(4,"便笺","恢复便笺的默认位置",()=>ResetDesktopPosition((int)Mini.TileKind.Notes));
            Add(tools,Pad(positions,0,6,0,3));
            Add(tools,Pad(T("仅重置当前屏幕组合的位置。",12,Muted),0,4,0,0));
            Add(columns,SectionPanel("widget",tools,15),2);
            return wrap;
        }
    }
}
