using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Automation;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        double lensX=.18,lensY=.50;
        FrameworkElement LiquidPage(){
            var wrap=Pad(Stack(),24,0,24,1);
            var back=BackButton(glassReturn);
            var restore=ActionBtn("\uE777","恢复光学默认值",delegate{
                p.Refraction=65;p.Edge=50;p.Dispersion=35;p.Highlight=72;p.CenterPower=62;p.Relief=72;
                ApplyOptics();Navigate(9,true);
            });
            Add(wrap,PageHeading("液态玻璃","LIQUID GLASS",Row(restore,Pad(back,8))));
            var stage=GridOf("*");stage.Height=158;stage.ClipToBounds=true;
            var poster=Add(stage,GridOf("*"));
            poster.Background=artwork.Banner(p,poster);
            RenderOptions.SetBitmapScalingMode(poster,BitmapScalingMode.HighQuality);
            var card=GridOf("*");card.Width=356;card.Height=104;
            card.HorizontalAlignment=H.Left;card.VerticalAlignment=V.Top;
            card.Cursor=Cursors.SizeAll;card.ToolTip="按住拖动，观察插画在边缘的折射";
            var lens=new LiquidLens();lens.Preview(poster);
            var blur=new BlurEffect{RenderingBias=RenderingBias.Performance};
            var texture=new VisualBrush(poster){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill,AutoLayoutContent=false};
            var plate=Box(texture);plate.Effect=blur;plate.Margin=new Thickness(-22);
            var sample=GridOf("*");
            sample.Clip=new RectangleGeometry(new Rect(0,0,card.Width,card.Height),30,30);
            Add(sample,plate);
            var veil=Add(sample,Box(B("#141A20")));
            Add(card,sample);Add(card,lens);
            var values=GridOf("* 1 * 1 *");
            for(int i=0;i<3;i++){
                int index=i;
                var group=Stack();group.VerticalAlignment=V.Center;group.HorizontalAlignment=H.Center;
                var label=T(new[]{"CPU","GPU","RAM"}[i],13,Yellow,true,Mono);
                var readout=T("",26,White,true,Din);
                Add(group,label);Add(group,Pad(readout,0,2));
                Add(values,group,i*2);
                if(i>0)Add(values,Box(B("#42FFFFFF"),null,40,1),i*2-1);
                Watch(delegate{readout.Text=Val(new[]{"cpu","gpu","ram"}[index],true);});
            }
            Add(card,Pad(values,15,0,15));Add(stage,card);
            var stamp=Box(B("#D614181D"),Pad(Row(Stripes(22,8,Yellow),Pad(T("拖动预览",12,White,true),8)),12,0,12),26);
            stamp.VerticalAlignment=V.Bottom;stamp.HorizontalAlignment=H.Right;stamp.IsHitTestVisible=false;
            Add(stage,Pad(stamp,0,0,13,12));
            Action place=delegate{
                double x=Math.Round(lensX*Math.Max(0,stage.ActualWidth-card.Width-28))+14;
                double y=Math.Round(lensY*Math.Max(0,stage.ActualHeight-card.Height-28))+14;
                card.Margin=new Thickness(x,y,0,0);
                texture.Viewbox=new Rect(x-22,y-22,card.Width+44,card.Height+44);
            };
            stage.SizeChanged+=delegate{place();};
            Point hold=new Point();
            card.MouseLeftButtonDown+=(s,e)=>{hold=e.GetPosition(card);card.CaptureMouse();e.Handled=true;};
            card.MouseMove+=(s,e)=>{
                if(!card.IsMouseCaptured)return;
                if(e.LeftButton!=MouseButtonState.Pressed){card.ReleaseMouseCapture();return;}
                var pt=e.GetPosition(stage);
                lensX=Math.Max(0,Math.Min(1,(pt.X-14-hold.X)/Math.Max(1,stage.ActualWidth-card.Width-28)));
                lensY=Math.Max(0,Math.Min(1,(pt.Y-14-hold.Y)/Math.Max(1,stage.ActualHeight-card.Height-28)));
                place();
            };
            card.MouseLeftButtonUp+=delegate{card.ReleaseMouseCapture();};
            Add(wrap,stage);
            var options=GridOf("* 14 *");
            var optics=Stack();var surfaces=Stack();
            var liveOptions=GridOf("* a");
            Action preview=delegate{
                lens.Set(p.Liquid,p.Refraction,p.Edge,p.Dispersion,p.Highlight,p.WidgetBlur,p.WidgetTransparency,30,p.CenterPower,p.Relief,p.MapDensity);
                blur.Radius=p.WidgetBlur*.24;veil.Opacity=.23+(100-p.WidgetTransparency)*.0061;
                liveOptions.IsEnabled=optics.IsEnabled=surfaces.IsEnabled=p.Liquid;
                liveOptions.Opacity=optics.Opacity=surfaces.Opacity=p.Liquid?1:.60;
            };
            Action update=delegate{preview();ApplyOptics();};
            var toggle=Switch("启用液态玻璃",p.Liquid,v=>{p.Liquid=v;update();});
            var mode=Stack();
            var master=SettingRow("启用液态玻璃",toggle,"拖动上方卡片预览光学参数，关闭后恢复原有材质。",50);
            Add(mode,master);Add(mode,Line());
            var statusLabel=T("",12,Muted,true);
            var enable=Switch("实时画面折射",p.LiveGlass,v=>{p.LiveGlass=v;update();Navigate(9,true);});
            var optionsFps=new[]{15,30,60};
            var rate=Options(new[]{"15","30","60"},Array.IndexOf(optionsFps,p.LiveRate),i=>{
                p.LiveRate=optionsFps[i];SceneFeed.Rate=p.LiveRate;Changed();Navigate(9,true);
            });
            var limit=Row(T("帧率上限",12,Muted),Pad(rate,8),Pad(T("FPS",12,Muted,true,Mono),6));
            limit.IsEnabled=p.LiveGlass;limit.Opacity=p.LiveGlass?1:.5;
            var kind=Row(T("实时画面折射",14,Ink,true),Pad(statusLabel,14));
            var liveLabel=Stack();liveLabel.VerticalAlignment=V.Center;Add(liveLabel,kind);
            var hint=T("仅在本机读取玻璃背后的画面，保留串流显示。采样不可用时自动切回毛玻璃。",12,Muted);
            hint.ToolTip="不保存或上传画面。遇到显示问题，可右键托盘选择「恢复界面显示」。";
            hint.TextWrapping=TextWrapping.Wrap;
            Add(liveLabel,Pad(hint,0,4));
            liveOptions.MinHeight=63;Add(liveOptions,Pad(liveLabel,0,4,14,4));Add(liveOptions,Row(limit,Pad(enable,20)),1);
            Watch(delegate{
                statusLabel.Text=!p.Liquid||!p.LiveGlass?"已关闭":p.Refraction==0?"折射强度为零":SceneFeed.Status;
            });
            Add(mode,liveOptions);Add(wrap,Pad(PanelOf(Pad(mode,16,0,16),false,0),0,10));
            Add(optics,Topline("光学参数","OPTICS"));
            Action<string,int,Action<int>> dial=(name,value,set)=>{
                var line=Slide(value,0,100,1," %",v=>{set(v);update();},176);
                var slider=(Slider)((StackPanel)line).Children[0];
                AutomationProperties.SetName(slider,name);
                Add(optics,SettingRow(name,line,null,34));
            };
            dial("折射强度",p.Refraction,v=>p.Refraction=v);
            dial("中心折射",p.CenterPower,v=>p.CenterPower=v);
            dial("等高线折射",p.Relief,v=>p.Relief=v);
            dial("边缘宽度",p.Edge,v=>p.Edge=v);
            dial("色散",p.Dispersion,v=>p.Dispersion=v);
            dial("高光亮度",p.Highlight,v=>p.Highlight=v);
            Add(surfaces,Topline("应用范围","SURFACES"));
            Add(surfaces,SettingRow("桌面工具",Switch("MINI 液态玻璃",p.LiquidWidget,v=>{p.LiquidWidget=v;update();}),p.LiveGlass?"点 MINI 的图钉，窗口可从小窗后经过。":"整块玻璃结合等高线折射桌面壁纸。",56));
            Add(surfaces,SettingRow("主面板",Switch("面板液态玻璃",p.LiquidPanel&&p.Material!=0,v=>{
                p.LiquidPanel=v;if(v&&p.Material==0){p.Material=1;Material();}update();Navigate(9,true);
            }),p.Material==0?"实色模式已暂停效果，开启时会切换为毛玻璃。":"概览和数据页支持实时折射，外观设置页保留兼容材质。",56));
            Add(surfaces,SettingRow("任务栏与数据条",Switch("任务栏液态玻璃",p.LiquidBar&&p.Style==6,v=>{
                p.LiquidBar=v;if(v)p.Style=6;update();Navigate(9,true);
            }),p.Style==6?(p.LiveGlass?"空闲区和数据条实时折射，避开系统图标。":"折射等高线，保持图标和指标清晰。"):"当前样式已暂停效果，开启时会切换为玻璃。",56));
            Add(surfaces,SettingRow("灵动岛",Switch("灵动岛液态玻璃",p.IslandGlass,v=>{p.IslandGlass=v;update();}),null,38));
            var levels=new[]{35,60,100};
            var density=Options(new[]{"35%","60%","100%"},Array.IndexOf(levels,p.ContourDensity),i=>{
                p.ContourDensity=levels[i];Contours.SetDensity(p.ContourDensity);update();Navigate(9,true);
            });
            density.ToolTip="100% 为原有密度。减少线条数量，保留主等高线和高光的清晰度。";
            Add(surfaces,SettingRow("等高线密度",density,null,39));
            Add(options,PanelOf(optics,false,16));Add(options,PanelOf(surfaces,false,16),2);
            Add(wrap,Pad(options,0,10));
            var bottom=GridOf("* a");bottom.Height=40;
            Add(bottom,T("密度决定线条数量，折射调节表面起伏。100% 为原有线距。",12,Muted));
            Add(bottom,Row(Btn("桌面工具",()=>Navigate(12),Ice),Pad(Btn("任务栏",()=>Navigate(4),Ice),6),Pad(Btn("灵动岛",()=>Navigate(10),Ice),6)),1);
            Add(wrap,bottom);preview();
            return wrap;
        }
        void ApplyOptics(){
            ApplyPanelLens();WidgetMaterial();ConfigureBar();
            if(island!=null)island.Apply(p);
            if(lyricWindow!=null)lyricWindow.Apply(p);
            if(islandPreview!=null)islandPreview.Surface.Set(p);
            Changed();
        }
    }
}
