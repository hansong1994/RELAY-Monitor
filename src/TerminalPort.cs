using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            readonly Grid PortLayer=new Grid();

            void BuildPort(){
                PortLayer.Children.Clear();
                Add(home,PortLayer);
                PortTool(165,"开始菜单设置",()=>PanelPage(16),
                    "M13 0H19L20 4 22 5 26 3 30 7 28 11 29 13 33 14V20L29 21 28 23 30 27 26 31 22 29 20 30 19 34H13L12 30 10 29 6 31 2 27 4 23 3 21 -1 20V14L3 13 4 11 2 7 6 3 10 5 12 4Z M23 17A7 7 0 1 1 9 17A7 7 0 1 1 23 17Z");
                PortTool(225,"RELAY 设置",()=>PanelPage(5),
                    "M0 2H10V0H16V9H10V7H0Z M18 2H32V7H18Z M0 14H20V12H26V21H20V19H0Z M28 14H32V19H28Z M0 26H5V24H11V33H5V31H0Z M13 26H32V31H13Z");
                PortTool(285,"切换快捷访问编辑模式",delegate{if(editing||assign!=null)Back();else EditPins();},
                    "M0 4H18L13 9H5V28H24V21L29 16V33H0Z M9 19L24 4 30 10 15 25 8 26Z M26 2L28 0 34 6 32 8Z");

                PortCard(0,170,132,-29,"全部应用",()=>Browse(-1),
                    "M18 0L26 5 18 10 10 5Z M8.5 6.7L16.8 12V21L8.5 16Z M19.2 12L27.5 6.7V16L19.2 21Z " +
                    "M0 21L7.5 17 15.6 22 8 26Z M0 23L7 27.5V36L0 31.5Z M9 27.5L17 23V31.5L9 36Z " +
                    "M20.4 22L28.5 17 36 21 28 26Z M19 23L27 27.5V36L19 31.5Z M29 27.5L36 23V31.5L29 36Z");
                PortCard(1,136,222,-15,"资源管理器",()=>Run("files"),
                    "M0 2H14L18 6H33V10H5L0 27Z M7 12H39L33 31H1Z M12 16L11 19H24L25 16Z");
                PortCard(2,116,314,-2,"性能总览",()=>Run("monitor"),
                    "M0 20H7L15 5 22 23 27 13H40V18H30L21 35 14 17 10 25H0Z");
                PortCard(3,132,406,14,"系统设置",()=>Run("windows"),
                    "M0 4L15 2V16H0Z M17 1.8L34 0V16H17Z M0 18H15V32L0 30Z M17 18H34V34L17 32.2Z");
                PortAccount();
            }

            // Only the surface moves. The contact area and the plate behind
            // it stay still at the pointer, including at the bevelled edges.
            Button PortAction(string title,Action run,Grid body,Grid surface,Action<bool> highlight){
                var key=Keycap(title,body,run,body.Width,body.Height);
                key.Template=TransparentButton();
                key.ToolTip=title;
                var shift=new TranslateTransform();
                surface.RenderTransform=shift;
                Action<bool> update=pressed=>{
                    bool active=key.IsMouseOver||key.IsKeyboardFocused;
                    highlight(active);
                    double target=pressed?2:active?-3:0;
                    if(!Motion){
                        shift.BeginAnimation(TranslateTransform.YProperty,null);
                        shift.Y=0;
                        return;
                    }
                    shift.BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(shift.Y,target,TimeSpan.FromMilliseconds(pressed?48:112)){
                            EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}
                        });
                };
                key.MouseEnter+=delegate{update(key.IsPressed);};
                key.MouseLeave+=delegate{update(false);};
                key.IsKeyboardFocusedChanged+=delegate{update(false);};
                key.PreviewMouseLeftButtonDown+=delegate{update(true);};
                key.LostMouseCapture+=delegate{update(false);};
                key.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Space&&!e.IsRepeat)update(true);};
                key.PreviewKeyUp+=(s,e)=>{if(e.Key==Key.Space)update(false);};
                return key;
            }

            void PortTool(double x,string title,Action run,string path){
                var body=new Grid{Width=42,Height=40,Background=Ghost};
                var face=Add(body,new Grid());
                var icon=At(face,Symbol(path,25,Paper),8.5,4,25,25);
                icon.Effect=new DropShadowEffect{BlurRadius=6,Opacity=.7,ShadowDepth=1};
                var underline=At(face,Box(B("#78C6CDC9")),7,36,28,2);
                var rest=underline.Background;
                var b=PortAction(title,run,body,face,hot=>{
                    ((Path)icon).Fill=hot?Yellow:Paper;
                    underline.Background=hot?Yellow:rest;
                });
                At(PortLayer,b,x-21,28,42,40);
                Angle(b,-9);
            }

            // Four fine conductors per key meet the dial at a common radius.
            void PortCable(double x,double y){
                double endY=HubY+(y-HubY)*.81;
                double endX=HubX-Math.Sqrt(274*274-(endY-HubY)*(endY-HubY));
                double start=x+54;
                var wire=new StreamGeometry();
                using(var g=wire.Open()){
                    for(int strand=0;strand<4;strand++){
                        double d=2.25*(strand-1.5);
                        g.BeginFigure(new Point(start,y+d),false,false);
                        g.BezierTo(new Point(start+36,y+d),new Point(endX-27,endY+d),new Point(endX,endY+d),true,false);
                    }
                }
                wire.Freeze();
                Add(PortLayer,new Path{Data=wire,Stroke=B("#9CCED3CF"),StrokeThickness=1.1,IsHitTestVisible=false});
            }

            void PortCard(int index,double x,double y,double tilt,string label,Action run,string mark){
                const double width=136,height=82;
                PortCable(x,y);
                var body=new Grid{Width=width,Height=height,Background=Ghost};
                var rear=Add(body,new Border{
                    Background=B("#72232B2C"),CornerRadius=new CornerRadius(6),
                    BorderThickness=new Thickness(1),BorderBrush=B("#91D0D5D4"),
                    RenderTransform=new TranslateTransform(9,(HubY-y)*.038)
                });
                rear.IsHitTestVisible=false;
                var face=Add(body,new Grid());
                var edge=Add(face,new Border{BorderBrush=B("#BDFFFFFF"),BorderThickness=new Thickness(1.1),CornerRadius=new CornerRadius(6)});
                var ceramic=Ramp("#F2F2EE","#CBCBC7",85);
                var plate=Add(face,new Border{Background=ceramic,Margin=new Thickness(3.2),CornerRadius=new CornerRadius(4)});
                if(index<2){
                    var relief=Contours.TaskbarTexture.Clone();
                    relief.Viewbox=new Rect(index==0?25:805,3,256,154);
                    relief.Viewport=new Rect(0,0,width-6,height-6);
                    relief.Freeze();
                    Add(face,new Border{Background=relief,Opacity=.22,Margin=new Thickness(3.2),CornerRadius=new CornerRadius(4)});
                }
                var emblem=Add(face,new Grid());
                Angle(emblem,-tilt*.78);
                if(index==2){
                    At(emblem,new Path{
                        Data=Geometry.Parse("M0 21A21 21 0 0 1 30 2L28 7A16 16 0 0 0 5 21Z M42 21A21 21 0 0 1 12 40L14 35A16 16 0 0 0 37 21Z"),
                        Fill=Yellow,Stretch=Stretch.Fill
                    },47,8,42,41);
                }
                int size=index==2?45:35;
                At(emblem,Symbol(mark,size,Ink),(width-size)/2,28-size/2d,size,size);
                var caption=At(emblem,Center(T(label,16,Ink,true)),9,49,118,24);
                TextOptions.SetTextFormattingMode(caption,TextFormattingMode.Ideal);
                var neutral=edge.BorderBrush;
                var button=PortAction(label,run,body,face,hot=>{
                    plate.Background=hot?White:ceramic;
                    edge.BorderBrush=hot?Yellow:neutral;
                });
                At(PortLayer,button,x-width/2,y-height/2,width,height);
                button.RenderTransformOrigin=new Point(.5,.5);
                button.RenderTransform=new SkewTransform(tilt,-1.9);
            }

            void PortAccount(){
                var body=new Grid{Width=246,Height=73,Background=Ghost};
                Add(body,new Border{Background=B("#942C3234"),CornerRadius=new CornerRadius(8),RenderTransform=new TranslateTransform(5,5),IsHitTestVisible=false});
                var face=Add(body,new Grid());
                var trim=Ramp("#6690D5CC","#EDFFC575",13);
                var bezel=Add(face,new Border{
                    CornerRadius=new CornerRadius(8),BorderBrush=trim,BorderThickness=new Thickness(1),
                    Background=Ramp("#F32B3034","#FE191B20",142)
                });
                At(face,Stripes(225,59,B("#09FCFCFC")),9,7,225,59);
                var frame=At(face,new Grid{Background=Ink},9,9,55,55);
                Add(frame,portrait);
                Angle(portrait,5);
                Add(frame,new Path{Data=Geometry.Parse("M0 15V0H16 M55 40V55H39"),Stroke=B("#8DE7CF"),StrokeThickness=2.1});
                string name=host.test?"管理员":Environment.UserName;
                At(face,T(name,17,White,true),74,6,125,24);
                At(face,T("WINDOWS ACCOUNT",9.5,Grey,true,Mono),75,29,127,15);
                At(face,Box(Ramp("#FFD86F","#28FFD86F",0)),75,46,124,1.5);
                At(face,up,74,49,129,20);
                At(face,new Border{CornerRadius=new CornerRadius(15,0,0,15),Background=B("#AB08090B")},205,21,40,31);
                At(face,Symbol("M0 0H4L10 8 4 16H0L6 8Z M8 0H12L18 8 12 16H8L14 8Z",17,Yellow),218,28,17,17);
                accountKey=PortAction("账户选项",ShowAccount,body,face,hot=>bezel.BorderBrush=hot?Yellow:trim);
                accountKey.ToolTip=name+"  ·  锁屏、切换用户、注销或打开账户信息";
                At(PortLayer,accountKey,106,478,246,73);
                Angle(accountKey,-5);

                var button=new Grid{Width=38,Height=38,Background=Ghost};
                var power=Add(button,new Grid());
                var red=B("#981E191A");
                var back=Add(power,Box(red));
                Add(power,Stripes(38,38,B("#C5E5473D")));
                Add(power,Symbol("M11 0H15V14H11Z M8 3A13 13 0 1 0 18 3L16.5 7A9 9 0 1 1 9.5 7Z",25,White));
                powerKey=PortAction("电源选项",ShowPower,button,power,hot=>back.Background=hot?AlarmRed:red);
                powerKey.ToolTip="睡眠、关机或重启";
                At(PortLayer,powerKey,48,480,38,38);
                Angle(powerKey,-5);
            }
        }
    }
}
