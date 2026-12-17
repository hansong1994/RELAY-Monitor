using System;
using System.Windows;
using System.Windows.Media;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            const double Eye=1400, RestPitch=-13, Rim=292, Well=248, LightRadius=272, LightZ=7;
            const double KeyRadius=Rim+38, PortWidth=140, PortHeight=82, PortStep=92;
            const double RailTop=124, RailHeight=400, RailLeft=693, RailGap=10;
            const double DockRadius=Well-12, DockTop=466;
            static readonly Projection RestView=new Projection(RestPitch,0);
            Projection projection=RestView;

            // Same camera and order of rotations as the mesh. In screen coordinates
            // the normal's Y component is inverted. Intersect a viewing ray through
            // (u,v) with the plane at local depth z, then require |p|² = r² + z².
            // The projected circle is an ellipse, generally tilted and off-centre.
            struct Projection {
                readonly double nx,ny,nz;
                internal Projection(double pitchDegrees,double yawDegrees){
                    double p=pitchDegrees*Math.PI/180,b=yawDegrees*Math.PI/180;
                    nx=Math.Cos(p)*Math.Sin(b);ny=Math.Sin(p);nz=Math.Cos(p)*Math.Cos(b);
                }
                internal Ring Circle(double r,double z=0){
                    double k=Eye*nz-z, d=r*r+z*z, q=Eye*Eye-d;
                    double h=nx*nx+ny*ny, minor=k*k+q*h;
                    double shift=(Eye*Eye*z-d*Eye*nz)/minor;
                    double s=d*Eye*Eye*nz*nz-Eye*Eye*z*z+minor*shift*shift*h;
                    return new Ring{
                        cx=HubX+shift*nx, cy=HubY+shift*ny,
                        xx=(k*k+q*nx*nx)/s, xy=q*nx*ny/s, yy=(k*k+q*ny*ny)/s,
                        radii=new Size(Math.Sqrt(s)/k,Math.Sqrt(s/minor)),
                        angle=Math.Atan2(nx,-ny)*180/Math.PI
                    };
                }
                internal Track Column(int column,bool rear=false){
                    bool right=column!=0;
                    double inner=KeyRadius+(column==2?TileW+RailGap:0);
                    if(rear)inner-=right?7:10;
                    double outer=inner+(right?TileW:PortWidth);
                    return new Track(Circle(inner+3),Circle(outer-3),right);
                }
            }
            struct Ring {
                internal double cx,cy,xx,xy,yy,angle;
                internal Size radii;
                internal double X(double y,bool right){
                    double v=y-cy;
                    double root=Math.Sqrt(Math.Max(0,xx-(xx*yy-xy*xy)*v*v));
                    return cx+((right?root:-root)-xy*v)/xx;
                }
                internal double Bottom(double x){
                    double u=x-cx;
                    return cy+(Math.Sqrt(Math.Max(0,yy-(xx*yy-xy*xy)*u*u))-xy*u)/yy;
                }
                internal void Arc(StreamGeometryContext g,Point end,SweepDirection direction){
                    g.ArcTo(end,radii,angle,false,direction,true,true);
                }
            }
            // The two sides of a key are distinct coaxial rings. A horizontal
            // slice cuts both rings, including when only part of a row is visible.
            struct Track {
                internal readonly Ring left,right;
                readonly bool east;
                internal Track(Ring inner,Ring outer,bool east){
                    this.east=east;left=east?inner:outer;right=east?outer:inner;
                }
                internal double L(double y){return left.X(y,east);}
                internal double R(double y){return right.X(y,east);}
                internal double Middle(double y){return (L(y)+R(y))*.5;}
                internal Geometry Key(double top,double height,double xOrigin,double yOrigin){
                    double a=top+3,b=top+height-3;
                    const double c=4.5;
                    var shape=new StreamGeometry();
                    using(var g=shape.Open()){
                        g.BeginFigure(new Point(L(a)+c-xOrigin,a-yOrigin),true,true);
                        g.LineTo(new Point(R(a)-c-xOrigin,a-yOrigin),true,false);
                        g.QuadraticBezierTo(new Point(R(a)-xOrigin,a-yOrigin),new Point(R(a+c)-xOrigin,a+c-yOrigin),true,false);
                        right.Arc(g,new Point(R(b-c)-xOrigin,b-c-yOrigin),east?SweepDirection.Clockwise:SweepDirection.Counterclockwise);
                        g.QuadraticBezierTo(new Point(R(b)-xOrigin,b-yOrigin),new Point(R(b)-c-xOrigin,b-yOrigin),true,false);
                        g.LineTo(new Point(L(b)+c-xOrigin,b-yOrigin),true,false);
                        g.QuadraticBezierTo(new Point(L(b)-xOrigin,b-yOrigin),new Point(L(b-c)-xOrigin,b-c-yOrigin),true,false);
                        left.Arc(g,new Point(L(a+c)-xOrigin,a+c-yOrigin),east?SweepDirection.Counterclockwise:SweepDirection.Clockwise);
                        g.QuadraticBezierTo(new Point(L(a)-xOrigin,a-yOrigin),new Point(L(a)+c-xOrigin,a-yOrigin),true,false);
                    }
                    shape.Freeze();return shape;
                }
            }
            static double PortY(int index){return 90+index*PortStep;}
            static double RailY(double index){return RailTop+8+index*RowPitch;}

            internal static Geometry SampleOrbitCard(int column,int row,bool rear=false){
                double top=column==0?PortY(row):RailY(row);
                return RestView.Column(column,rear).Key(top+(rear?6:0),column==0?PortHeight:TileH,0,0);
            }
            internal static Geometry SampleOrbitRing(double radius,double z,double from=0,double sweep=360){
                var ring=RestView.Circle(radius,z);
                double p=RestPitch*Math.PI/180;
                int count=(int)Math.Ceiling(sweep/120);
                var curve=new StreamGeometry();
                using(var g=curve.Open()){
                    for(int i=0;i<=count;i++){
                        var a=RingPoint(from+sweep*i/count,radius);
                        double scale=Eye/(Eye+a.Y*Math.Sin(p)-z*Math.Cos(p));
                        var pt=new Point(HubX+scale*a.X,HubY+scale*(a.Y*Math.Cos(p)+z*Math.Sin(p)));
                        if(i==0)g.BeginFigure(pt,sweep==360,sweep==360);
                        else ring.Arc(g,pt,SweepDirection.Clockwise);
                    }
                }
                curve.Freeze();return curve;
            }
        }
    }
}
