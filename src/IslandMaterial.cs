using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal sealed class IslandMaterial : Grid
    {
        readonly LiquidLens lens=new LiquidLens(true);
        readonly Border shade=new Border(), lines=new Border(), rim=new Border();
        readonly Border scene=new Border{Visibility=Visibility.Collapsed};
        readonly ImageBrush picture=new ImageBrush{Stretch=Stretch.Fill,TileMode=TileMode.FlipXY};
        readonly BlurEffect haze=new BlurEffect{RenderingBias=RenderingBias.Performance};
        internal bool Supported{get{return lens.Supported;}}
        internal bool HasLive{get{return picture.ImageSource!=null;}}
        internal IslandMaterial(){
            IsHitTestVisible=false;
            var shape=new RectangleGeometry(new Rect(0,0,IslandFace.W,IslandFace.H),20,20);
            shape.Freeze();Clip=shape;
            scene.Background=picture;
            Children.Add(scene);
            Children.Add(lens);
            Children.Add(shade);
            // Reserve contrast around the readouts, leaving the terrain
            // strongest in the open middle of the strip.
            var mask=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(94,255,255,255),0));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(130,255,255,255),.32));
            mask.GradientStops.Add(new GradientStop(Colors.White,.55));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(140,255,255,255),.76));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(68,255,255,255),1));
            mask.Freeze();lines.OpacityMask=mask;
            Children.Add(lines);
            rim.CornerRadius=new CornerRadius(20);
            Children.Add(rim);
        }
        internal void Preview(FrameworkElement source){
            lens.Preview(source);
        }
        internal void Live(BitmapSource pixels){
            picture.ImageSource=pixels;
            scene.Visibility=pixels==null?Visibility.Collapsed:Visibility.Visible;
            lens.Live(pixels);
        }
        static Color Tint(double opacity){
            return Color.FromArgb((byte)Math.Round(Math.Max(0,Math.Min(1,opacity))*255),27,29,32);
        }
        internal void Set(Prefs p){
            // The island is a click-through layered window. Keep the lens and
            // the fallback shading in WPF, separate from the Win32 accent path.
            bool solid=PlatformSupport.IsWindows10&&SystemParameters.HighContrast;
            bool glass=!solid&&p.IslandGlass&&p.Liquid;
            int blur=glass?p.IslandBlur:0;
            int radius=(int)Math.Ceiling(blur*.14);
            haze.Radius=radius;
            scene.Effect=radius>0?haze:null;
            scene.Margin=new Thickness(-radius);
            picture.Viewport=new Rect(radius/(IslandFace.W+2d*radius),radius/(IslandFace.H+2d*radius),
                IslandFace.W/(IslandFace.W+2d*radius),IslandFace.H/(IslandFace.H+2d*radius));
            lens.Set(glass,p.Refraction,p.Edge,p.Dispersion,p.Highlight,blur,100,20,p.CenterPower,p.Relief,p.IslandContours);
            if(glass){
                double tint=p.IslandTint*.01;
                var coat=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
                coat.GradientStops.Add(new GradientStop(Tint(tint*.27),0));
                coat.GradientStops.Add(new GradientStop(Tint(tint*.88),.125));
                coat.GradientStops.Add(new GradientStop(Tint(tint),.38));
                coat.GradientStops.Add(new GradientStop(Tint(tint*1.04),.79));
                coat.GradientStops.Add(new GradientStop(Tint(tint*.52),1));
                coat.Freeze();shade.Background=coat;
                var edge=new LinearGradientBrush{StartPoint=new Point(.25,0),EndPoint=new Point(.5,1)};
                byte gleam=(byte)Math.Min(242,38+p.Highlight*1.9);
                edge.GradientStops.Add(new GradientStop(Color.FromArgb(gleam,252,254,255),0));
                edge.GradientStops.Add(new GradientStop(Color.FromArgb(26,227,243,255),.54));
                edge.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(gleam*.64),218,242,255),1));
                edge.Freeze();rim.BorderBrush=edge;
                rim.BorderThickness=new Thickness(1.0);
            }else{
                shade.Background=new SolidColorBrush(Color.FromArgb(solid?(byte)255:(byte)Math.Round(2.55*p.IslandOpacity),37,35,37));
                rim.BorderBrush=new SolidColorBrush(Color.FromArgb(38,255,255,255));
                rim.BorderThickness=new Thickness(.75);
            }
            // A translucent etched line on the same ridges remains readable
            // under the tinted coating, including when the GPU effect is off.
            lines.Background=Contours.TaskbarTexture;
            lines.Opacity=solid?0:p.IslandContours*.0075;
        }
    }
}
