using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;
namespace Relay {
    internal partial class Main : Window
    {
        static Brush B(string hex) {var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze();return b;}
        static readonly Brush Ink=B("#202224"), Muted=B("#62686B"), Paper=B("#ECEEED"), White=Brushes.White, Soft=B("#F4F5F4"), Rule=B("#DFE2E2"), Yellow=B("#FFE128"), Grey=B("#B8BDBE"), Dark=B("#191B1D"), Ghost=Brushes.Transparent, AlarmRed=B("#DB4A28");
        static readonly FontFamily Ya=new FontFamily("Microsoft YaHei UI"), Din=new FontFamily("Bahnschrift"), Mono=new FontFamily("Consolas"), IconFont=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly string[] DevicePaths={
         "M5,5H19V19H5Z M9,9H15V15H9Z M8,5V2 M12,5V2 M16,5V2 M8,19V22 M12,19V22 M16,19V22 M5,8H2 M5,12H2 M5,16H2 M19,8H22 M19,12H22 M19,16H22",
         "M2,5H22V17H2Z M5,20H16 M1,3V19 M9,11A2.5,2.5 0 1 1 4,11A2.5,2.5 0 1 1 9,11 M19.5,11A3.5,3.5 0 1 1 12.5,11A3.5,3.5 0 1 1 19.5,11",
         "M2,6H22V17H2Z M6,9V14 M10,9V14 M14,9V14 M18,9V14 M4,20H12 M14,20H20",
         "M3,20H21 M4,17V13 M9,17V9 M14,17V5 M19,17V1",
         "M2,13L5,4H19L22,13V20H2Z M2,13H22 M5,16.5H8 M17,16.5H19",
         "M2,4H22V18H2Z M7,21H17 M12,18V21 M5,12H8L10,8L14,14L16,10H19",
         "M2,4H22V20H2Z M5,13H8L11,8L14,16L17,11H19"
        };
        static FrameworkElement DeviceIcon(int group,Brush c){
            var p=new Path {Data=Geometry.Parse(DevicePaths[group]),Stroke=c,StrokeThickness=1.85,Width=24,Height=24};
            return new Viewbox{Width=21,Height=21,Child=p,Margin=new Thickness(0,0,9,0)};
        }
        static TextBlock T(string text,double size=14,Brush brush=null,bool bold=false,FontFamily font=null)
        {
            return new TextBlock{ Text=text,FontSize=size,Foreground=brush??Ink,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,
                FontFamily=font??Ya,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=V.Center};
        }
        static TextBlock I(string glyph, double n=16, Brush color=null){return T(glyph,n,color,false,IconFont);}
        static StackPanel Stack(bool horizontal=false){return new StackPanel{Orientation=horizontal?Orientation.Horizontal:Orientation.Vertical};}
        static StackPanel Row(params UIElement[] parts) {var r=Stack(true);foreach(var p in parts)r.Children.Add(p);return r;}
        static Grid GridOf(string cols,string rows="*"){
            var g=new Grid();
            foreach(string c in cols.Split(' '))g.ColumnDefinitions.Add(new ColumnDefinition{Width=Len(c)});
            foreach(string r in rows.Split(' '))g.RowDefinitions.Add(new RowDefinition{Height=Len(r)});
            return g;
        }
        static GridLength Len(string v){return v=="*"?new GridLength(1,GridUnitType.Star):v=="a"?GridLength.Auto:new GridLength(double.Parse(v,CultureInfo.InvariantCulture));}
        static U Add<U>(Panel p,U e,int col=0,int row=0) where U:UIElement {p.Children.Add(e);if(col>0)Grid.SetColumn(e,col);if(row>0)Grid.SetRow(e,row);return e;}
        static U Pad<U>(U e,double l,double t=0,double r=0,double b=0) where U:FrameworkElement {e.Margin=new Thickness(l,t,r,b);return e;}
        static Border Box(Brush color,UIElement child=null,double h=double.NaN,double w=double.NaN){return new Border{Background=color,Height=h,Width=w,Child=child};}
        static Border Line(){return Box(Rule,null,1);}
        static Button Btn(object content,Action act,Brush bg=null,Brush fg=null,double height=32,double px=13,double font=13){
            var b=new Button{Content=content,Background=bg??White,Foreground=fg??Ink,Height=height,FontSize=font,FontFamily=Ya,
                FontWeight=FontWeights.Medium,Padding=new Thickness(px,0,px,0),BorderThickness=new Thickness(0),HorizontalContentAlignment=H.Center,VerticalContentAlignment=V.Center};
            b.Click+=delegate{act();};return b;
        }
        static Button ActionBtn(string glyph,string title,Action act,bool highlight=false) {
            var b=Btn(Row(I(glyph,14),Pad(T(title,13,null,true),7)),act,highlight?Yellow:White);
            return b;
        }
        static CheckBox Switch(string hint,bool val, Action<bool> act){
            var cb=new CheckBox{ToolTip=hint, IsChecked=val, VerticalAlignment=V.Center};
            System.Windows.Automation.AutomationProperties.SetName(cb,hint);
            cb.Click+=delegate{act(cb.IsChecked==true);};
            return cb;
        }
        static Grid Topline(string text,string code,UIElement right=null){
            var g=GridOf("* a");g.Height=48;
            Add(g,Row(Box(Yellow,null,16,5),Pad(T(text,16,Ink,true),9),Pad(T(code,11,Muted,true,Mono),12,2)));
            if(right!=null)Add(g,right,1);return g;
        }
        static Border Stripes(double width,double h,Brush color){
            var dg=new GeometryDrawing(null,new Pen(color,2.5),Geometry.Parse("M -3,8 L 2,-1 M 3,8 L 8,-1 M 9,8 L 14,-1"));
            var b=new DrawingBrush(dg){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,6,7),ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,6,7)};
            b.Freeze();return Box(b,null,h,width);
        }
        Artwork artwork;
        BitmapImage ridge {get{return artwork.Image;}}
        internal static FrameworkElement EndfieldLogo(double size,Brush color){
            var path=new Path{Data=LogoIcon.Mark,Fill=color,Height=size,Width=size*.923,Stretch=Stretch.Uniform,VerticalAlignment=V.Center};
            path.SetBinding(UIElement.EffectProperty,new Binding("Color"){Source=color,Mode=BindingMode.OneWay,Converter=LogoContrast.Shared});
            return path;
        }
    }

    internal sealed class Wave : FrameworkElement
    {
        internal History Log;
        internal Metric Primary, Secondary;
        internal int Range;
        internal bool Night, Large;
        internal static readonly Color Gold=Color.FromRgb(255,222,28), Coal=Color.FromRgb(37,42,44), Amber=Color.FromRgb(199,149,1);
        int cursor=-1;
        protected override void OnMouseMove(MouseEventArgs e){
            if(!Large)return;
            cursor=(int)e.GetPosition(this).X;InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e){cursor=-1;InvalidateVisual();}
        protected override void OnRender(DrawingContext dc)
        {
            double w=ActualWidth,h=ActualHeight;
            if(w<20||h<12)return;
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
            var grid=new Pen(new SolidColorBrush(Night?Color.FromArgb(35,255,255,255):Color.FromArgb(28,30,30,30)),1);
            double top=Large?12:5,baseY=h-(Large?23:4),span=baseY-top;
            int steps=Large?4:3;
            for(int k=0;k<=steps;k++){
                double y=Math.Floor(top+span*k/steps)+.5;
                dc.DrawLine(grid,new Point(0,y),new Point(w,y));
            }
            grid.DashStyle=new DashStyle(new[]{2d,4d},0);
            for(int j=1;j<12;j++){double x=Math.Floor(w*j/12)+.5;dc.DrawLine(grid,new Point(x,top),new Point(x,baseY));}
            var rows=Log.Rows;
            if(rows.Count==0)return;
            int from=Log.First(Range);
            double cap=0;
            for(int i=from;i<rows.Count;i++){
                double v=Metric.Value(rows[i].Data,Primary.Key); if(v>cap)cap=v;
                if(Secondary!=null){v=Metric.Value(rows[i].Data,Secondary.Key);if(v>cap)cap=v;}
            }
            cap=Primary.Unit=="%"?Math.Min(100,Math.Max(10,Math.Ceiling(cap*1.1/10)*10)):Math.Max(1,cap*1.1);
            DateTime end=rows.Last().Time;
            double window=Math.Min(Range,Math.Max(6,(end-rows[from].Time).TotalSeconds));
            int idx=-1; double distance=double.MaxValue;
            for(int a=Secondary==null?0:1;a>=0;a--){
                Metric metric=a==0?Primary:Secondary;
                Color ink=a==1?Amber:Night?Gold:Coal;
                Brush brush=new SolidColorBrush(ink);
                var points=new List<Point>();
                for(int i=from;i<rows.Count;i++){
                    double val=Metric.Value(rows[i].Data,metric.Key);
                    if(double.IsNaN(val))continue;
                    double x=3+(w-7)*(1-(end-rows[i].Time).TotalSeconds/window);
                    if(x<0)continue;
                    double y=baseY-Math.Min(1,Math.Max(0,val/cap))*span;
                    if(a==0 && cursor>=0 && Math.Abs(cursor-x)<distance){idx=i;distance=Math.Abs(cursor-x);}
                    points.Add(new Point(x,y));
                }
                if(points.Count==0)continue;
                StreamGeometry line=new StreamGeometry();
                using(var path=line.Open()){
                    path.BeginFigure(points[0],true,false);
                    for(int i=1;i<points.Count;i++)path.LineTo(points[i],true,true);
                    path.LineTo(new Point(points.Last().X,baseY+1),false,false);
                    path.LineTo(new Point(points[0].X,baseY+1),false,false);
                }
                line.Freeze();
                var fill=new LinearGradientBrush(Color.FromArgb((byte)(Night?70:42),ink.R,ink.G,ink.B),Color.FromArgb(4,ink.R,ink.G,ink.B),90);
                dc.DrawGeometry(fill,new Pen(brush,Large?2.0:1.65){LineJoin=PenLineJoin.Round},line);
                dc.DrawEllipse(new SolidColorBrush(Night||a==1?ink:Gold),new Pen(brush,1.2),points.Last(),3.1,3.1);
            }
            if(!Large)return;
            var scale=Label(Primary.Format(cap),Brushes.DimGray);
            dc.DrawText(scale,new Point(w-scale.Width-3,top+2));
            for(int k=0;k<=4;k++){
                var ft=Label(end.AddSeconds(window*(k/4d-1)).ToLocalTime().ToString("HH:mm:ss"),Brushes.DimGray);
                dc.DrawText(ft,new Point((w-ft.Width)*k/4,h-15));
            }
            if(idx<0)return;
            var curr=rows[idx];
            double xx=3+(w-7)*(1-(end-curr.Time).TotalSeconds/window);
            dc.DrawLine(new Pen(Brushes.Gray,1),new Point(xx,0),new Point(xx,baseY));
            var text=Label(curr.Time.ToLocalTime().ToString("HH:mm:ss")+"   "+Primary.Format(Metric.Value(curr.Data,Primary.Key)),Brushes.White);
            double left=Math.Max(0,Math.Min(xx+8,w-text.Width-20));
            dc.DrawRectangle(new SolidColorBrush(Coal),null,new Rect(left,0,text.Width+20,26));
            dc.DrawText(text,new Point(left+10,6));
        }
        FormattedText Label(string s,Brush b){return new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),12,b,VisualTreeHelper.GetDpi(this).PixelsPerDip);}
    }
}
