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
            readonly Grid instruments=new Grid(), dock=new Grid();
            TextBlock watt,energyTitle,downlink,uplink;

            void OrbitBackdrop(){
                Add(scenery,Box(Ramp("#E0050C0F","#AD0A1012",75)));
                var halo=new RadialGradientBrush{
                    Center=new Point(.87,.86),GradientOrigin=new Point(.87,.86),RadiusX=.76,RadiusY=.89};
                halo.GradientStops.Add(new GradientStop(Color.FromArgb(143,106,134,133),0));
                halo.GradientStops.Add(new GradientStop(Color.FromArgb(0,8,12,12),1));
                Add(scenery,Box(halo));
                Add(scenery,new Contours{Opacity=.18,IsHitTestVisible=false});
                var linework=new DrawingGroup();
                using(var dc=linework.Open()){
                    dc.DrawRectangle(Ghost,null,new Rect(0,0,W,D));
                    dc.PushClip(new RectangleGeometry(new Rect(0,0,W,D)));
                    foreach(double r in new[]{321d,486,518})
                        dc.DrawEllipse(null,new Pen(B("#3AA4B6B7"),.85),new Point(HubX,HubY+36),r,r);
                    var wire=new Pen(B("#36C9D6DA"),.8);
                    dc.DrawLine(wire,new Point(55,601),new Point(267,-20));
                    dc.DrawLine(wire,new Point(785,-40),new Point(1100,214));
                    var pen=new Pen(B("#9DE1EFEC"),1);
                    foreach(var c in new[]{new Point(90,165),new Point(334,177),new Point(79,427),new Point(717,401),
                        new Point(238,18),new Point(984,515),new Point(366,556),new Point(707,42)}){
                        dc.DrawLine(pen,new Point(c.X-6,c.Y),new Point(c.X+6,c.Y));
                        dc.DrawLine(pen,new Point(c.X-1,c.Y-6),new Point(c.X+1,c.Y+6));
                    }
                    dc.DrawEllipse(null,new Pen(Yellow,1),new Point(978,477),5,5);
                    dc.Pop();
                }
                linework.Freeze();
                Add(scenery,new Image{Source=new DrawingImage(linework),Stretch=Stretch.Fill});
            }

            void OrbitHeader(){
                var id=GridOf("38 *","21 13");
                id.Effect=labelShadow;
                var mark=EndfieldLogo(31,Yellow);
                Add(id,mark);Grid.SetRowSpan(mark,2);
                Add(id,T("RELAY",18,White,true,Din),1);
                Add(id,T("个人终端",10,Paper,true),1,1);
                At(canvas,id,22,26,108,34);
                var closeFace=new Ellipse{Fill=Paper,Stroke=B("#BFC8CCCC"),StrokeThickness=1.2};
                var icon=GridOf("*");
                Add(icon,new Ellipse{Stroke=Paper,StrokeThickness=1});
                Add(icon,Pad(closeFace,3,3,3,3));
                Add(icon,Center(I("\uE711",12,Ink)));
                var close=At(canvas,Keycap("关闭个人终端",icon,CollapseMenu,27,26),983,23,27,26);
                close.Template=TransparentButton();
                close.ToolTip="关闭个人终端   Esc";
                close.MouseEnter+=delegate{closeFace.Fill=Yellow;};
                close.MouseLeave+=delegate{closeFace.Fill=Paper;};
                At(home,Row(clock,Pad(date,10),Pad(Box(Mist,null,13,1),14,0,14),T("ESC",11,Paper,true,Mono),
                    Pad(T("收起",11,Paper),6)),34,561,284,31);
            }

            void OrbitListing(bool listing){
                // One text field preserves the IME composition, caret and focus
                // when crossing between the map and application search.
                searchFrame.Margin=listing?new Thickness(349,21,0,0):new Thickness(757,554,0,0);
                searchFrame.Width=listing?342:252;searchFrame.Height=listing?39:36;
                searchFrame.CornerRadius=new CornerRadius(listing?2:18);
                searchFrame.BorderThickness=new Thickness(1);
                if(listing)RestCamera();
            }

            void BuildOrbit(){
                watt=T("",17,White,true,Din);energyTitle=T("",12,Paper,true);
                downlink=T("",14,White,true,Din);uplink=T("",14,White,true,Din);
                BuildDisc();
                Add(home,pieces);
                Add(home,instruments);
                var strip=GridOf("* * *");
                string[] tags={"CPU","GPU","RAM"};
                var readings=new[]{cpu,gpuText,ram};
                for(int i=0;i<3;i++){
                    int groupNo=i;
                    var cell=GridOf("29 34 53");cell.Width=116;
                    var meter=Add(cell,new Grid{Width=26,Height=26});
                    Add(meter,new Path{Data=Geometry.Parse("M7 2H19L25 13 19 24H7L1 13Z"),Fill=B("#C012171B"),Stroke=Yellow,StrokeThickness=1.35});
                    var symbol=DeviceIcon(i,White);symbol.Margin=new Thickness(0);symbol.Width=15;symbol.Height=15;
                    Add(meter,symbol);
                    Add(cell,Center(T(tags[i],12,Paper,true,Din)),1);
                    Add(cell,Center(readings[i]),2);
                    var key=Keycap(Metric.Groups[i]+"占用率",cell,delegate{
                        Go(delegate{host.group=groupNo;host.detail=tags[groupNo].ToLowerInvariant();host.Reveal();host.Navigate(1);});
                    },116,35);
                    key.ToolTip="查看"+Metric.Groups[i]+"详情";
                    Add(strip,key,i);
                }
                var panel=new Border{Background=B("#DA101417"),Child=strip,CornerRadius=new CornerRadius(22),
                    BorderBrush=B("#52656F6C"),BorderThickness=new Thickness(1)};
                At(instruments,panel,354,21,356,42);
                panel.RenderTransform=new RotateTransform(-1,178,21);
                var energy=GridOf("32 64 54 19");energy.Width=169;energy.Height=27;
                var bolt=Symbol("M5 0H18L12 11H22L5 31 9 17H0Z",28,Yellow);
                Add(energy,bolt);
                Add(energy,Center(energyTitle),1);
                Add(energy,Center(watt),2);
                Add(energy,Center(I("\uE76C",13,Paper)),3);
                var shell=new Border{CornerRadius=new CornerRadius(15),Background=B("#ED313537"),Child=energy,Width=171,Height=29,
                    BorderBrush=B("#8A777E7A"),BorderThickness=new Thickness(1)};
                var power=Keycap("电源与电池",shell,()=>Run("power"),171,30);
                power.Template=TransparentButton();power.ToolTip="打开电源与电池设置";
                power.MouseEnter+=delegate{shell.BorderBrush=Yellow;};
                power.MouseLeave+=delegate{shell.BorderBrush=Mist;};
                At(instruments,power,306,76,171,30);
                power.RenderTransform=new RotateTransform(-3,85,15);
                var traffic=GridOf("26 81 26 81");traffic.Width=214;
                Add(traffic,Center(I("\uE74B",16,Yellow)));
                Add(traffic,downlink,1);
                Add(traffic,Center(I("\uE74A",16,Paper)),2);
                Add(traffic,uplink,3);
                var speeds=Keycap("网络速度",traffic,()=>Go(delegate{
                    host.group=3;host.detail="down";host.Reveal();host.Navigate(1);
                }),222,28,B("#CF0B0F10"));
                speeds.ToolTip="下载和上传速度  ·  查看网络详情";
                At(instruments,speeds,424,429,222,28);
                Add(home,dock);
                DockButton(false);DockButton(true);
            }

            void DockButton(bool right){
                const string shape="M1 1L105 1 129 7 181 7Q186 7 186 13L186 61Q186 66 180 66Q72 65 1 1Z";
                var face=new Grid{Width=188,Height=68};
                var body=new Grid{Width=188,Height=68};
                var path=Geometry.Parse(shape);path.Freeze();
                var backing=new Path{Data=path,Fill=B("#E9070A0A"),StrokeThickness=5,Stroke=B("#BE0A0B09")};
                Add(body,backing);
                Add(body,face);
                var metal=Ramp("#AA8803","#53440C",86);
                var plate=Add(face,new Path{Data=path,Fill=metal,Stroke=Yellow,StrokeThickness=1.6});
                var edge=Add(face,new Path{Data=Geometry.Parse("M74 46H183V63 Q122 62 74 46Z"),Fill=Yellow});
                if(right){
                    foreach(var element in new[]{backing,plate,edge})element.RenderTransform=new ScaleTransform(-1,1,94,34);
                }
                At(face,Stripes(28,6,B("#80181714")),right?10:150,50,28,6);
                var symbol=Symbol(right?"M0 16H5V28H0Z M9 11H14V28H9Z M18 16H23V28H18Z M27 7H32V28H27Z M0 10L10 1 20 8 28 0H21V-4H34V9H30V3L21 14 11 7 3 14Z":
                    "M11 0H23V10H11Z M15 12H19V16H30V21H26V19H8V21H4V16H15Z M0 22H12V32H0Z M22 22H34V32H22Z",23,White);
                At(face,symbol,right?102:57,15,26,24);
                string label=right?"资源详情":"进程管理";
                At(face,Center(T(label,16,White,true)),right?15:87,12,81,29);
                var button=Keycap(label,body,()=>PanelPage(right?1:2),188,68);
                button.Template=TransparentButton();
                var lift=new TranslateTransform();
                face.RenderTransform=lift;
                Action update=delegate{
                    bool on=button.IsMouseOver||button.IsKeyboardFocused;
                    plate.Fill=on?B("#BD9A04"):metal;
                    if(Motion)lift.BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(on?-4:0,TimeSpan.FromMilliseconds(100)));
                };
                button.MouseEnter+=delegate{update();};
                button.MouseLeave+=delegate{update();};
                button.IsKeyboardFocusedChanged+=delegate{update();};
                At(dock,button,right?536:341,466,188,68);
            }
            void UpdateOrbit(){
                var battery=host.test?null:IslandBattery.Read();
                bool portable=battery!=null&&battery.HasBattery;
                bool powerKnown=host.Val("cpuPower",true)!="—";
                energyTitle.Text=portable?(battery.Charging?"充电中":"电量"):powerKnown?"CPU 功耗":"供电";
                watt.Text=portable?(battery.Percent>=0?battery.Percent+"%":"—"):powerKnown?
                    host.Val("cpuPower",true):battery!=null&&battery.PluggedIn==true?"AC":"—";
                downlink.Text=host.Val("down",true);
                uplink.Text=host.Val("up",true);
            }
        }
    }
}
