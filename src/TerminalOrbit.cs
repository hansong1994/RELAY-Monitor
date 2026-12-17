using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            readonly Grid instruments=new Grid(), dock=new Grid();
            TextBlock watt,energyTitle,downlink,uplink;

            readonly Path guides=new Path{Stroke=B("#3AA4B6B7"),StrokeThickness=.85,IsHitTestVisible=false};
            void ProjectGuides(){
                var lines=new GeometryGroup();
                foreach(double radius in new[]{KeyRadius-14,KeyRadius+2*TileW+RailGap+14,519}){
                    var ring=projection.Circle(radius);
                    var center=new Point(ring.cx,ring.cy);
                    lines.Children.Add(new EllipseGeometry(center,ring.radii.Width,ring.radii.Height){
                        Transform=new RotateTransform(ring.angle,center.X,center.Y)});
                }
                lines.Freeze();guides.Data=lines;
            }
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
                    var wire=new Pen(B("#36C9D6DA"),.8);
                    dc.DrawLine(wire,new Point(55,601),new Point(267,-20));
                    dc.DrawLine(wire,new Point(785,-40),new Point(1100,214));
                    var pen=new Pen(B("#9DE1EFEC"),1);
                    foreach(var c in new[]{new Point(58,159),new Point(334,177),new Point(33,427),new Point(717,401),
                        new Point(238,18),new Point(1004,523),new Point(366,556),new Point(707,42)}){
                        dc.DrawLine(pen,new Point(c.X-6,c.Y),new Point(c.X+6,c.Y));
                        dc.DrawLine(pen,new Point(c.X-1,c.Y-6),new Point(c.X+1,c.Y+6));
                    }
                    dc.Pop();
                }
                linework.Freeze();
                Add(scenery,new Image{Source=new DrawingImage(linework),Stretch=Stretch.Fill});
                Add(mapArt,guides);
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

            readonly Path[] dockBack=new Path[2],dockPlate=new Path[2],dockStripe=new Path[2];
            const double DockWidth=177, DockHeight=72;
            static Geometry DockContour(Ring ring,bool right,bool stripe,double originX,double originY){
                double sign=right?1:-1;
                double top=DockTop+(stripe?45:1),y=top-originY;
                double cx=HubX-originX,neck=stripe?8:5;
                double x=cx+sign*neck;
                var tip=new Point(ring.X(top,right)-originX,y);
                var arc=new StreamGeometry();
                using(var g=arc.Open()){
                    g.BeginFigure(tip,true,true);
                    if(!stripe){
                        g.LineTo(new Point(cx+sign*76,y),true,false);
                        g.LineTo(new Point(cx+sign*49,y+6),true,false);
                        g.LineTo(new Point(x+sign*5,y+6),true,false);
                        g.QuadraticBezierTo(new Point(x,y+6),new Point(x,y+11),true,false);
                    }else g.LineTo(new Point(x,y),true,false);
                    double bottom=ring.Bottom(x+originX)-originY;
                    g.LineTo(new Point(x,bottom-4),true,false);
                    g.QuadraticBezierTo(new Point(x,bottom),new Point(x+sign*4,ring.Bottom(x+originX+sign*4)-originY),true,false);
                    ring.Arc(g,tip,right?SweepDirection.Counterclockwise:SweepDirection.Clockwise);
                }
                arc.Freeze();return arc;
            }
            internal static Geometry SampleOrbitDock(bool right){
                return DockContour(RestView.Circle(DockRadius),right,false,0,0);
            }
            static double DockX(bool right){return right?HubX:HubX-DockWidth;}
            void ProjectDock(){
                var outer=projection.Circle(DockRadius);
                var trim=projection.Circle(DockRadius-3);
                for(int i=0;i<2;i++){
                    bool right=i==1;
                    dockBack[i].Data=dockPlate[i].Data=DockContour(outer,right,false,DockX(right),DockTop);
                    dockStripe[i].Data=DockContour(trim,right,true,DockX(right),DockTop);
                }
            }
            void DockButton(bool right){
                int i=right?1:0;
                var body=new Grid{Width=DockWidth,Height=DockHeight};
                var metal=Ramp("#AA8803","#53440C",86);
                dockBack[i]=Add(body,new Path{Fill=B("#E9070A0A"),StrokeThickness=5,Stroke=B("#BE0A0B09"),StrokeLineJoin=PenLineJoin.Round});
                dockPlate[i]=Add(body,new Path{Fill=metal,Stroke=Yellow,StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round});
                dockStripe[i]=Add(body,new Path{Fill=Yellow});
                At(body,Stripes(28,6,B("#80181714")),right?12:DockWidth-40,50,28,6);
                var face=Add(body,new Grid{IsHitTestVisible=false});
                var symbol=Symbol(right?"M0 16H5V28H0Z M9 11H14V28H9Z M18 16H23V28H18Z M27 7H32V28H27Z M0 10L10 1 20 8 28 0H21V-4H34V9H30V3L21 14 11 7 3 14Z":
                    "M11 0H23V10H11Z M15 12H19V16H30V21H26V19H8V21H4V16H15Z M0 22H12V32H0Z M22 22H34V32H22Z",23,White);
                At(face,symbol,right?86:DockWidth-110,12,24,24);
                string label=right?"资源详情":"进程管理";
                At(face,Center(T(label,16,White,true)),right?12:DockWidth-84,11,72,29);
                var active=B("#BD9A04");
                var button=PortAction(label,()=>PanelPage(right?1:2),body,face,on=>dockPlate[i].Fill=on?active:metal);
                At(dock,button,DockX(right),DockTop,DockWidth,DockHeight);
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
