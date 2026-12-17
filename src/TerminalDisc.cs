using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            const double HubX=532, HubY=293;
            internal static readonly int[][] LightArcs={
                new[]{125,46},new[]{174,32},new[]{210,32},new[]{300,38},new[]{344,49}
            };
            readonly AxisAngleRotation3D pitch=new AxisAngleRotation3D(new Vector3D(1,0,0),RestPitch);
            readonly AxisAngleRotation3D yaw=new AxisAngleRotation3D(new Vector3D(0,1,0),0);
            DiffuseMaterial chart;
            static Point RingPoint(double angle,double radius){
                var a=angle*Math.PI/180;
                return new Point(Math.Cos(a)*radius,Math.Sin(a)*radius);
            }

            // Two concentric rows of vertices form a disk, a bezel or the
            // vertical wall of the recess. Positive Z points at the viewer.
            static DiffuseMaterial Band(Model3DGroup assembly,double inner,double z0,double outer,double z1,
                Brush brush,double from=0,double sweep=360){
                var mesh=new MeshGeometry3D();
                double diameter=2*Math.Max(inner,outer);
                int count=Math.Max(2,(int)Math.Ceiling(sweep/1.5));
                for(int i=0;i<=count;i++){
                    var v=RingPoint(from+sweep*i/count,1);
                    for(int j=0;j<2;j++){
                        double r=j==0?inner:outer;
                        double x=r*v.X, y=r*v.Y;
                        mesh.Positions.Add(new Point3D(x,-y,j==0?z0:z1));
                        mesh.TextureCoordinates.Add(new Point(.5+x/diameter,.5+y/diameter));
                    }
                    if(i==0)continue;
                    int k=2*i;
                    var indices=mesh.TriangleIndices;
                    indices.Add(k-2);indices.Add(k+1);indices.Add(k-1);
                    if(inner==0)continue;
                    indices.Add(k-2);indices.Add(k);indices.Add(k+1);
                }
                mesh.Freeze();
                var material=new DiffuseMaterial(brush);
                assembly.Children.Add(new GeometryModel3D(mesh,material){BackMaterial=material});
                return material;
            }
            static Brush RingFace(){
                // A single reusable texture keeps all the small graduations
                // on the same plane, even at a steep angle during opening.
                const double n=Rim;
                var art=new DrawingGroup();
                using(var dc=art.Open()){
                    dc.PushTransform(new TranslateTransform(n,n));
                    dc.DrawRectangle(Ramp("#252B2D","#0B1012",101),null,new Rect(-n,-n,n*2,n*2));
                    foreach(double r in new[]{250d,253,276,283,287})
                        dc.DrawEllipse(null,new Pen(B("#46647272"),.55),new Point(),r,r);
                    var minor=new Pen(B("#6E899590"),.7);
                    var major=new Pen(B("#CCD4DCD4"),1.1);
                    for(int i=0;i<240;i++){
                        double a=i*1.5;
                        dc.DrawLine(i%10==0?major:minor,RingPoint(a,255),RingPoint(a,i%10==0?263:258));
                    }
                    foreach(double a in new[]{-146d,-73,-14,62,147,176}){
                        var p=RingPoint(a,266);
                        dc.PushTransform(new RotateTransform(a,p.X,p.Y));
                        dc.DrawGeometry(Yellow,null,Triangle(p.X,p.Y,5));
                        dc.Pop();
                    }
                    dc.Pop();
                }
                var ink=new DrawingBrush(art);
                ink.Freeze();
                return ink;
            }
            static Geometry Triangle(double x,double y,double r){
                var g=new StreamGeometry();
                using(var path=g.Open()){
                    path.BeginFigure(new Point(x-r,y),true,true);
                    path.LineTo(new Point(x+r,y-r*.76),true,false);
                    path.LineTo(new Point(x+r,y+r*.76),true,false);
                }
                g.Freeze();return g;
            }
            void BuildDisc(){
                var scene=new Viewport3D{IsHitTestVisible=false,ClipToBounds=false};
                scene.Camera=new PerspectiveCamera(new Point3D(0,0,Eye),new Vector3D(0,0,-1),
                    new Vector3D(0,1,0),2*Math.Atan(W/(2*Eye))*180/Math.PI){NearPlaneDistance=850,FarPlaneDistance=1900};
                var assembly=new Model3DGroup();
                assembly.Children.Add(new AmbientLight(Colors.White));
                Band(assembly,Rim,-85,Rim,0,Ramp("#424A48","#0C1113",39));
                Band(assembly,282,-86,Rim,-85,B("#373C3F"));
                Band(assembly,Well,0,Rim,0,RingFace());
                Band(assembly,Well,-44,Well,0,Ramp("#080B0D","#282D30",97));
                chart=Band(assembly,0,-44,Well,-44,Dark);
                Band(assembly,Well-.8,.7,Well+.4,.7,B("#DAAB52"));
                Band(assembly,Rim-2.6,.6,Rim-1.9,.6,B("#707C7D"));
                foreach(var arc in LightArcs){
                    Band(assembly,LightRadius-3,0,LightRadius-3,LightZ,B("#89928E"),arc[0],arc[1]);
                    Band(assembly,LightRadius-3,LightZ,LightRadius+3,LightZ,B("#F5F5F0"),arc[0],arc[1]);
                }
                foreach(int a in new[]{119,171,208,242,297,339,396})
                    Band(assembly,LightRadius-3,LightZ,LightRadius+3,LightZ,Yellow,a,2);
                var transform=new Transform3DGroup();
                transform.Children.Add(new RotateTransform3D(pitch));
                transform.Children.Add(new RotateTransform3D(yaw));
                assembly.Transform=transform;
                scene.Children.Add(new ModelVisual3D{Content=assembly});
                At(mapArt,scene,HubX-W/2,HubY-D/2,W,D);
                SetOrbitMap();
            }

            void SetOrbitMap(){
                if(chart==null)return;
                var art=new DrawingGroup();
                var box=new Rect(0,0,900,900);
                using(var dc=art.Open()){
                    if(host.atlas==null)dc.DrawRectangle(Contours.TaskbarTexture,null,box);
                    else dc.DrawImage(host.atlas,box);
                    dc.DrawRectangle(Ramp("#36032930","#51252920",120),null,box);
                    var darken=new RadialGradientBrush();
                    darken.GradientStops.Add(new GradientStop(Color.FromArgb(10,7,13,16),.45));
                    darken.GradientStops.Add(new GradientStop(Color.FromArgb(210,2,8,10),1));
                    dc.DrawRectangle(darken,null,box);
                    var gridPen=new Pen(B("#22D0E8E9"),.85);
                    for(int i=0;i<900;i+=75){
                        dc.DrawLine(gridPen,new Point(i,0),new Point(i,900));
                        dc.DrawLine(gridPen,new Point(0,i),new Point(900,i));
                    }
                    var cross=new Pen(B("#A4D3E8E6"),1.8);
                    for(int x=150;x<=750;x+=150)for(int y=150;y<=750;y+=150){
                        dc.DrawLine(cross,new Point(x-6,y),new Point(x+6,y));
                        dc.DrawLine(cross,new Point(x,y-6),new Point(x,y+6));
                    }
                }
                var brush=new DrawingBrush(art);brush.Freeze();
                chart.Brush=brush;
            }
        }
    }
}
