using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;
using Forms=System.Windows.Forms;

namespace Relay
{
    internal partial class Main
    {
        bool importingIcon;
        void ImportAppPicture(string path){
            if(importingIcon||closing)return;
            importingIcon=true;Notify("正在导入图标…");
            ThreadPool.QueueUserWorkItem(delegate{
                System.Windows.Media.Imaging.BitmapSource source=null;
                try{source=IconPicture.Import(path);}catch(Exception){}
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    importingIcon=false;if(closing)return;
                    if(source==null){Notify("请选择不超过 32 MiB 的有效 ICO 或图片文件");return;}
                    localAppPicture=source;
                    p.IconCrop=new AvatarCrop();p.AppIconMode=3;
                    PaintAppIcon(true);Notify("已导入本地图标");
                    if(page==14)Navigate(14,true);
                }));
            });
        }
        void BrowseAppPicture(){
            var file=new Microsoft.Win32.OpenFileDialog{Title="选择应用图标",CheckFileExists=true,
                Filter="图标与图片|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.webp|所有文件|*.*"};
            if(file.ShowDialog(this)==true)ImportAppPicture(file.FileName);
        }
        FrameworkElement Palette(string name,string initial,string[] colors,Action<string> apply){
            var line=GridOf("* a");line.Height=43;
            var preset=Row();Add(line,preset);
            var swatches=new Border[colors.Length];
            var sample=Box(new SolidColorBrush(HexToColor(initial)),null,24,24);
            sample.BorderBrush=B("#40212325");sample.BorderThickness=new Thickness(1);
            var hex=new TextBox{FontFamily=Mono,FontSize=14,Width=83,Height=30,MaxLength=7,Text="#"+initial,
                Background=White,Foreground=Ink,BorderBrush=Grey,BorderThickness=new Thickness(1),
                VerticalContentAlignment=V.Center,VerticalAlignment=V.Center,HorizontalContentAlignment=H.Center};
            InputMethod.SetIsInputMethodEnabled(hex,false);
            AutomationProperties.SetName(hex,name+"色值");
            hex.ToolTip="输入六位十六进制颜色值，按 Enter 确认。";
            string selected=initial;
            Action mark=delegate{
                for(int i=0;i<colors.Length;i++)swatches[i].BorderBrush=selected==colors[i]?Ink:Ghost;
                sample.Background=new SolidColorBrush(HexToColor(selected));hex.Text="#"+selected;
            };
            Action<string> use=value=>{
                value=Prefs.IconHex(value.Trim().TrimStart('#'),"");
                if(value==""){mark();Notify("色值应为六位十六进制数");return;}
                if(selected==value){mark();return;}
                selected=value;mark();apply(selected);
            };
            for(int i=0;i<colors.Length;i++){
                string color=colors[i];
                var chip=Box(new SolidColorBrush(HexToColor(color)),null,24,24);
                chip.BorderBrush=B("#38222528");chip.BorderThickness=new Thickness(1);
                var border=swatches[i]=Box(Ghost,chip,32,32);
                border.BorderThickness=new Thickness(2);
                var btn=Btn(border,()=>{if(selected==color)apply(color);else use(color);},Ghost,Ink,32,0);
                AutomationProperties.SetName(btn,name+" #"+color);btn.ToolTip="#"+color;
                Add(preset,Pad(btn,0,0,3));
            }
            hex.GotKeyboardFocus+=delegate{hex.SelectAll();};
            hex.LostKeyboardFocus+=delegate{use(hex.Text);};
            hex.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Enter||e.Key==Key.Escape){
                    if(e.Key==Key.Enter)use(hex.Text);else mark();
                    hex.SelectAll();e.Handled=true;
                }
            };
            var pick=Btn("更多颜色",delegate{
                var c=HexToColor(selected);
                using(var d=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B)}){
                    if(d.ShowDialog()==Forms.DialogResult.OK)
                        use(d.Color.R.ToString("X2")+d.Color.G.ToString("X2")+d.Color.B.ToString("X2"));
                }
            },White,Ink,31,9,12);
            AutomationProperties.SetName(pick,name+"更多颜色");
            Add(line,Row(sample,Pad(hex,8),Pad(pick,6)),1);mark();return line;
        }
        FrameworkElement BrandingPage(){
            var wrap=Pad(Stack(),24,0,24,14);
            var reset=ActionBtn("\uE777","恢复默认图标和底色",delegate{
                p.AppIconMode=0;p.PanelBase="E2E6E6";p.IconBase="191B1D";p.MiniTint=false;p.IconClear=false;
                ApplyPalette();Material();PaintAppIcon(true);Navigate(14,true);
            });
            AutomationProperties.SetName(reset,"恢复默认图标和底色");
            Add(wrap,PageHeading("图标与底色","PERSONALIZATION",Row(reset,Pad(BackButton(brandReturn),8))));
            var cols=GridOf("292 14 *");Add(wrap,cols);
            var demo=Stack();
            var stage=GridOf("*");stage.Height=241;stage.ClipToBounds=true;
            var art=Box(artwork.Cover(false,true));art.Margin=new Thickness(-26);
            art.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=28};Add(stage,art);
            Add(stage,Box(B("#A914191E")));Add(stage,Box(Contours.TaskbarTexture));
            var picture=new Image{Width=138,Height=138,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.HighQuality);
            var sample=Stack();sample.VerticalAlignment=V.Center;
            Add(sample,picture);var label=T("RELAY   /   界标",15,White,true);label.HorizontalAlignment=H.Center;
            Add(sample,Pad(label,0,11));Add(stage,sample);Add(demo,stage);
            var notes=Stack();
            var traySample=new Image{Width=18,Height=18};
            var small=GridOf("* a");small.Height=44;
            Add(small,T("托盘预览",13,Ink,true));Add(small,Box(Ink,Pad(Row(I("\uE70E",10,White),Pad(traySample,13)),10,0,10),30),1);
            Add(notes,small);
            refreshBrand=delegate{
                picture.Source=IconBitmap(180);
                traySample.Source=p.AppIconMode==0&&p.LogoInTray?AppIconArt.Preview(null,logoInk.Color,
                    LogoIcon.Luminance(logoInk.Color)>.18?Color.FromRgb(12,14,16):Colors.White,false,24):IconBitmap(24);
            };
            refreshBrand();
            Add(notes,Line());
            var help=T("图标应用到主面板、托盘与安装器创建的快捷方式。可将本地图片或 ICO 文件拖到这里。",12,Muted);
            help.TextWrapping=TextWrapping.Wrap;help.LineHeight=20;Add(notes,Pad(help,0,10,0,8));
            Add(demo,Pad(notes,15,4,15,6));Add(cols,PanelOf(demo,false,0));
            var right=Stack();Add(cols,right,2);
            var icons=Stack();
            var upload=ActionBtn("\uE898","导入本地图标",BrowseAppPicture,true);
            AutomationProperties.SetName(upload,"导入本地图标");
            Add(icons,Topline("应用图标","ICON",upload));
            var options=new UniformGrid{Rows=1,Columns=4};
            string[] modes={"原始图标","终末地 Logo","角色头像","本地图片"};
            for(int i=0;i<modes.Length;i++){
                int mode=i;bool current=mode==p.AppIconMode;
                var b=Btn(modes[i],delegate{
                    if(mode==3&&localAppPicture==null){
                        localAppPicture=IconPicture.Load();if(localAppPicture==null){BrowseAppPicture();return;}
                    }
                    p.AppIconMode=mode;PaintAppIcon(true);Navigate(14,true);
                },current?Ink:White,current?White:Ink,32,5);
                AutomationProperties.SetName(b,"图标来源 "+modes[i]);Add(options,Pad(b,0,0,i==3?0:4));
            }
            Add(icons,options);
            if(p.AppIconMode==2){
                var list=Roster;
                var select=new ComboBox{ItemsSource=list.Select(DisplayName).ToList(),Height=30,Width=160,
                    SelectedIndex=list.FindIndex(item=>item.Key==p.IconOperator),VerticalContentAlignment=V.Center};
                AutomationProperties.SetName(select,"图标角色");
                select.SelectionChanged+=delegate{
                    if(select.SelectedIndex<0)return;
                    p.IconOperator=list[select.SelectedIndex].Key;PaintAppIcon(true);
                };
                Add(icons,SettingRow("选择角色",select,"与灵动岛头像独立。",54));
            }else if(p.AppIconMode==3){
                var dial=Slide(p.IconCrop.Zoom,100,400,5," %",v=>{p.IconCrop.Zoom=v;PaintAppIcon(true);},128);
                var slider=(Slider)((StackPanel)dial).Children[0];
                AutomationProperties.SetName(slider,"图标缩放");
                var restore=Btn("重置",delegate{p.IconCrop=new AvatarCrop();slider.Value=100;PaintAppIcon(true);},White,Ink,28,8,12);
                Add(icons,SettingRow("拖动左图调整取景",Row(dial,Pad(restore,10)),null,54));
                Point start=new Point();Rect frame=Rect.Empty;
                picture.Cursor=Cursors.SizeAll;
                picture.MouseLeftButtonDown+=(s,e)=>{start=e.GetPosition(picture);frame=appPictureBrush.Viewbox;picture.CaptureMouse();e.Handled=true;};
                picture.MouseLeftButtonUp+=delegate{picture.ReleaseMouseCapture();};
                picture.MouseMove+=(s,e)=>{
                    if(!picture.IsMouseCaptured||frame.IsEmpty)return;
                    var delta=e.GetPosition(picture)-start;
                    double width=picture.ActualWidth*(p.IconClear?1:.875);
                    p.IconCrop.X=frame.X+frame.Width*(.5-delta.X/width);
                    p.IconCrop.Y=frame.Y+frame.Height*(.5-delta.Y/width);
                    PaintAppIcon(true);
                };
                picture.PreviewMouseWheel+=(s,e)=>{slider.Value=Math.Max(100,Math.Min(400,slider.Value+Math.Sign(e.Delta)*10));e.Handled=true;};
            }else{
                var tip=T(p.AppIconMode==0?"选择图标底色会自动切换到可调色的终末地 Logo。":"在下方调节 Logo 色相、饱和度和亮度。",12,Muted);tip.Padding=new Thickness(0,16,0,0);tip.Height=54;
                Add(icons,tip);
            }
            Add(icons,Line());
            var noBase=Switch("透明图标背景",p.AppIconMode!=0&&p.IconClear,v=>{
                if(p.AppIconMode==0)p.AppIconMode=1;
                p.IconClear=v;PaintAppIcon(true);Navigate(14,true);
            });
            Add(icons,SettingRow("图标底色",Row(T("透明背景",12,Muted),Pad(noBase,8)),null,33));
            Add(icons,Palette("图标底色",p.IconBase,new[]{"191B1D","FFFFFF","FFE128","FF804D","82C9E0","5F68B4","198375"},color=>{
                bool redraw=p.AppIconMode==0||p.IconClear;
                p.IconBase=color;p.IconClear=false;if(p.AppIconMode==0)p.AppIconMode=1;
                PaintAppIcon(true);if(redraw)Navigate(14,true);
            }));
            Add(right,PanelOf(Pad(icons,15,4,15,9),false,0));
            var colors=Stack();
            var copy=Switch("同步桌面工具底色",p.MiniTint,v=>{p.MiniTint=v;ApplyPalette();WidgetMaterial();Changed();});
            Add(colors,Topline("主界面底色","PANEL",Row(T("同步桌面工具",13,Ink,true),Pad(copy,8))));
            Add(colors,Palette("主界面底色",p.PanelBase,new[]{"E2E6E6","FFFFFF","F9E5A5","F5C7BE","B9E4EE","D5CBF3","B4E0CA"},color=>{
                p.PanelBase=color;ApplyPalette();Material();Changed();
            }));
            Add(colors,Pad(T("深色会自动调亮以保持文字清晰。透明度沿用各窗口的设置。",12,Muted),0,4,0,13));
            Add(right,Pad(PanelOf(Pad(colors,15,3,15),false,0),0,12));
            Add(wrap,Pad(LogoSettings(),0,12));
            wrap.AllowDrop=true;
            wrap.DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            wrap.Drop+=(s,e)=>{
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null&&paths.Length>0)ImportAppPicture(paths[0]);e.Handled=true;
            };
            return wrap;
        }
    }
}
