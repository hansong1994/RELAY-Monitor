using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Automation;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            static readonly Brush Milk=B("#F0F2F2ED"),Shade=B("#CC111519"),Mist=B("#66FFFFFF");
            static U At<U>(Panel p,U item,double x,double y,double w,double h) where U:FrameworkElement{
                item.HorizontalAlignment=H.Left;item.VerticalAlignment=V.Top;
                item.Margin=new Thickness(x,y,0,0);item.Width=w;item.Height=h;return Add(p,item);
            }
            static Button Keycap(string label,UIElement item,Action run,double w,double h,Brush color=null){
                var b=Btn(item,run,color??Ghost,Ink,h,0);b.Width=w;
                AutomationProperties.SetName(b,label);return b;
            }
            static LinearGradientBrush Ramp(string a,string b,double angle){
                return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),angle);
            }
            static TextBlock Center(TextBlock text){text.TextAlignment=TextAlignment.Center;return text;}
            static FrameworkElement Symbol(string path,int size,Brush color){
                var pic=new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Fill=color,Stretch=Stretch.Uniform,Width=size,Height=size};
                return pic;
            }
            // Fade the complete stack once so overlapping textures don't
            // compound alpha. Keep controls outside this animation layer.
            readonly Grid scenery=new Grid{IsHitTestVisible=false}, mapArt=new Grid();
            readonly Border listShade=Box(B("#B4101519"));
            internal static double BackdropOpacity(Prefs prefs){
                return 1-prefs.TerminalTransparency/100d;
            }
            // Keep standalone labels legible over light windows even when the
            // illustration is fully transparent. Tiles already have a backing.
            readonly DropShadowEffect labelShadow=new DropShadowEffect{BlurRadius=4,ShadowDepth=1,Color=Colors.Black};
            void UpdateContrast(Panel panel){
                double strength=Math.Min(1,host.p.TerminalTransparency/55d);
                labelShadow.Opacity=strength;
                foreach(UIElement item in panel.Children){
                    if(item is TextBlock||item is StackPanel||item==stats||item is Button&&panel!=home)
                        item.Effect=strength>0?labelShadow:null;
                }
            }
            readonly Grid stats=GridOf("* * *"), identity=GridOf("32 11 121 38");
            readonly BlurEffect artFrost=new BlurEffect{RenderingBias=RenderingBias.Performance};
            Border menuBackdrop;
            Border searchFrame;
            void Build(){
                cpu=T("",17,White,true,Din);gpuText=T("",17,White,true,Din);ram=T("",17,White,true,Din);
                clock=T("",23,White,true,Din);date=T("",11,Grey,false,Mono);up=T("",12,Paper);
                portrait=Box(Ghost,null,50,50);
                var backdrop=menuBackdrop=Box(host.artwork.Cover(false,true));backdrop.Opacity=orbit?.46:.28;
                backdrop.Margin=new Thickness(-64);
                Add(canvas,scenery);
                Add(scenery,Box(B("#B0181D22")));Add(scenery,backdrop);
                if(orbit)OrbitBackdrop();
                else{
                    Add(scenery,Box(Ramp("#66393E42","#D3070D0E",82)));
                    Add(scenery,new Contours{Opacity=.33,IsHitTestVisible=false});
                }
                Add(scenery,mapArt);
                At(scenery,listShade,0,77,W,523);
                Add(canvas,home);Add(canvas,drawer);
                if(orbit){BuildOrbit();BuildPort();}
                else{Map();LeftBank();Footer();}
                Add(home,pins);pins.IsHitTestVisible=true;
                if(orbit)OrbitHeader();else Header();
                if(searchFrame==null)searchFrame=SearchFrame();
                At(canvas,searchFrame,349,21,342,39);
                Add(canvas,new Border{BorderThickness=new Thickness(1),BorderBrush=B("#56F3F7F6"),IsHitTestVisible=false});
            }
            void Header(){
                // One shared center line for the mark, the two-line title and the
                // gear. Let WPF size the text instead of positioning baselines.
                At(canvas,identity,29,20,202,40);
                TextOptions.SetTextFormattingMode(identity,TextFormattingMode.Ideal);
                var mark=EndfieldLogo(34,Yellow);mark.HorizontalAlignment=H.Center;
                Add(identity,mark);
                var caption=Stack();caption.VerticalAlignment=V.Center;
                var title=T("个人终端",21,White,true);
                var subtitle=T("PERSONAL TERMINAL",10,Grey,true,Mono);
                title.LineStackingStrategy=subtitle.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
                title.LineHeight=25;subtitle.LineHeight=13;
                Add(caption,title);Add(caption,subtitle);Add(identity,caption,2);
                var gear=Keycap("开始菜单设置",I("\uE713",21,White),()=>PanelPage(16),38,36);
                gear.ToolTip="开始菜单设置";Add(identity,gear,3);
                ClassicMeters();
                At(canvas,Keycap("关闭个人终端",I("\uE711",18,White),Dismiss,36,36,B("#28101518")),978,21,36,36);
            }
            Border SearchFrame(){
                var field=GridOf("39 * 32");
                Add(field,Center(I("\uE721",16,Yellow)));
                var hint=Add(field,Pad(T("搜索应用与系统功能",14,B("#D3D8DC")),4),1);
                hint.IsHitTestVisible=false;
                search.MaxLength=128;search.Background=Ghost;search.BorderThickness=new Thickness(0);search.CaretBrush=Yellow;
                search.Foreground=White;search.FontSize=14;search.FontFamily=Ya;search.VerticalContentAlignment=V.Center;search.Height=36;
                search.FocusVisualStyle=null;
                AutomationProperties.SetName(search,"搜索应用与系统功能");Add(field,search,1);
                var clear=Keycap("清空搜索",I("\uE711",13,White),delegate{search.Clear();FocusSearch();},31,34);
                clear.Visibility=Visibility.Hidden;Add(field,clear,2);
                search.TextChanged+=delegate{
                    hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
                    clear.Visibility=search.Text.Length==0?Visibility.Hidden:Visibility.Visible;
                    if(host.terminal!=this)return;
                    cursorIndex=0;
                    if(search.Text.Length!=0){assign=null;editing=false;}
                    Display();
                };
                var frame=Box(B("#DE101316"),field);frame.BorderThickness=new Thickness(1,1,1,2);frame.BorderBrush=B("#8D95999B");
                field.MouseLeftButtonDown+=delegate{FocusSearch();};
                search.GotKeyboardFocus+=delegate{frame.BorderBrush=B("#DFC539");};
                search.LostKeyboardFocus+=delegate{frame.BorderBrush=B("#8D95999B");};
                return frame;
            }
            void ClassicMeters(){
                int col=0;
                foreach(var value in new[]{cpu,gpuText,ram}){
                    var g=GridOf("*","16 21");
                    Add(g,Center(T(new[]{"CPU","GPU","RAM"}[col],12,Yellow,true,Mono)));
                    Add(g,Center(value),0,1);
                    Add(stats,g,col++);
                }
                At(canvas,stats,751,20,208,38);
            }
            static Point Polar(double angle,double r){
                double a=angle*Math.PI/180;
                return new Point(520+Math.Cos(a)*r,286+Math.Sin(a)*r);
            }
            static void Arc(DrawingContext dc,double r,double start,double end,Brush brush,double width){
                var path=new StreamGeometry();
                using(var c=path.Open()){
                    c.BeginFigure(Polar(start,r),false,false);
                    c.ArcTo(Polar(end,r),new Size(r,r),0,end-start>180,SweepDirection.Clockwise,true,false);
                }
                dc.DrawGeometry(null,new Pen(brush,width),path);
            }
            static Image Dial(){
                var graphic=new DrawingGroup{ClipGeometry=new RectangleGeometry(new Rect(0,0,W,D))};
                using(var dc=graphic.Open()){
                    dc.DrawRectangle(Ghost,null,new Rect(0,0,W,D));
                    var centre=new Point(520,286);
                    foreach(int radius in new[]{281,311,462,480})
                        dc.DrawEllipse(null,new Pen(B("#2DFFFFFF"),1),centre,radius,radius);
                    dc.DrawEllipse(B("#CF101314"),new Pen(B("#B70B0E10"),7),centre,267,267);
                    dc.DrawEllipse(null,new Pen(Mist,1),centre,259,259);
                    for(int i=0;i<180;i++){
                        double a=i*2;
                        dc.DrawLine(new Pen(i%5==0?B("#9EFFFFFF"):B("#65FFFFFF"),i%5==0?1.5:.75),Polar(a,261),Polar(a,i%5==0?267:264));
                    }
                    for(int i=0;i<4;i++){
                        double angle=146+i*19;
                        Arc(dc,274,angle,angle+17.3,i==2?Yellow:Milk,6);
                        for(int k=-1;k<=1;k++){
                            double offset=angle+8.6+k*.44;
                            dc.DrawLine(new Pen(Mist,1),Polar(offset,284),Polar(offset,330));
                        }
                    }
                    for(int i=0;i<5;i++){
                        double angle=-34+i*14;
                        Arc(dc,274,angle,angle+12.3,Milk,5);
                        dc.DrawLine(new Pen(Mist,1),Polar(angle+6,281),Polar(angle+6,316));
                    }
                    foreach(double a in new[]{40,72,106,128,225,319}){
                        dc.DrawLine(new Pen(Mist,1),Polar(a,263),Polar(a,295));
                        dc.DrawEllipse(Dark,new Pen(Yellow,1),Polar(a,310),3,3);
                    }
                }
                graphic.Freeze();return new Image{Source=new DrawingImage(graphic),Stretch=Stretch.Fill,IsHitTestVisible=false};
            }
            internal void SetMap(){
                if(orbit){SetOrbitMap();return;}
                terrain.Background=host.atlas==null?(Brush)Contours.TaskbarTexture:new ImageBrush(host.atlas);
            }
            void Map(){
                At(mapArt,Dial(),0,0,W,D);
                SetMap();terrain.CornerRadius=new CornerRadius(255);
                RenderOptions.SetBitmapScalingMode(terrain,BitmapScalingMode.HighQuality);
                At(mapArt,terrain,265,31,510,510);
                var vignette=new RadialGradientBrush();
                vignette.GradientStops.Add(new GradientStop(Colors.Transparent,.58));
                vignette.GradientStops.Add(new GradientStop(Color.FromArgb(175,1,6,8),1));
                At(mapArt,new Border{CornerRadius=new CornerRadius(255),Background=vignette},265,31,510,510);
                Add(home,pieces);
                At(home,Center(T("RELAY",21,White,true,Din)),457,549,126,28);
                At(home,Center(T("ENDFIELD",9,Grey,true,Mono)),459,573,122,15);
                At(home,Stripes(27,6,Mist),448,560,27,6);
                At(home,Stripes(27,6,Mist),565,560,27,6);
            }
            static ControlTemplate TransparentButton(){
                return new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
            }
            static void Angle(FrameworkElement item,double skew){
                item.RenderTransformOrigin=new Point(.5,.5);
                item.RenderTransform=new SkewTransform(skew,0);
            }
            void LeftBank(){
                var keys=new[]{"all","files","monitor","windows"};
                var titles=new[]{"全部应用","文件资源管理器","性能总览","系统设置"};
                var marks=new[]{
                    "M0 0H11V11H0Z M14 0H25V11H14Z M0 14H11V25H0Z M19.5 12L27 19.5 19.5 27 12 19.5Z",
                    "M0 3H11L14 6H28V9H4L0 22Z M5 11H32L28 25H1Z",
                    "M0 3H32V21H19V24H24V27H8V24H13V21H0Z M3 6V18H29V6Z M4 12H9L13 7 18 15 21 11H28V13H22L18 18 13 11 10 14H4Z",
                    "M0 3L11 1.5V12H0Z M13 1.3L26 0V12H13Z M0 14H11V24.5L0 23Z M13 14H26V26L13 24.8Z"};
                for(int i=0;i<4;i++){
                    int n=i;
                    var body=GridOf("*","47 29");body.Width=161;body.Height=76;
                    Add(body,Symbol(marks[i],i==2?34:29,Ink));Add(body,Center(T(titles[i],16,Ink,true)),0,1);
                    var face=Box(i==0?Ramp("#FFEC64","#FFE02A",77):Ramp("#F7F9FAF6","#CEDBDCD8",80),body);
                    face.CornerRadius=new CornerRadius(6);
                    var rim=new Border{BorderBrush=Mist,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(3),Child=face};
                    var key=Keycap(titles[i],rim,delegate{if(n==0)Browse(-1);else Run(keys[n]);},169,84);
                    At(home,key,new[]{86,50,39,56}[i],89+96*i,169,84);
                    double angle=new[]{-18d,-8,1,11}[i];
                    Angle(key,angle);Angle(body,-angle);
                    key.MouseEnter+=delegate{face.Background=Yellow;rim.BorderBrush=White;};
                    key.MouseLeave+=delegate{face.Background=n==0?Yellow:Ramp("#F7F9FAF6","#CEDBDCD8",80);rim.BorderBrush=Mist;};
                }
            }
            void Footer(){
                var user=GridOf("67 * 22");user.Width=236;user.Height=63;
                var photo=Box(B("#4CFFFFFF"),portrait,54,54);
                Add(user,photo);
                var copy=GridOf("*","31 21");copy.VerticalAlignment=V.Center;
                Add(copy,T(host.test?"管理员":Environment.UserName,17,White,true));
                Add(copy,up,0,1);
                Add(user,copy,1);
                Add(user,Center(I("\uE70E",13,Yellow)),2);
                accountKey=Keycap("账户选项",user,ShowAccount,248,71,B("#D51C2022"));
                accountKey.BorderBrush=Yellow;accountKey.BorderThickness=new Thickness(0,0,3,1);
                accountKey.ToolTip="锁屏、切换用户、注销或打开账户信息";
                At(home,accountKey,82,499,248,71);Angle(accountKey,-6);Angle(user,6);
                powerKey=Keycap("电源选项",Center(I("\uE7E8",23,White)),ShowPower,42,42,B("#CDAB332B"));
                powerKey.ToolTip="睡眠、关机或重启";At(home,powerKey,27,514,42,42);Angle(powerKey,-6);
                var bottom=Row(T("ESC",12,White,true,Mono),Pad(T("收起",12,Grey),7),Pad(Box(Mist,null,20,1),19,0,19),date,Pad(clock,12));
                At(home,bottom,777,536,240,40);
            }
        }
    }
}
