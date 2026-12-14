using System;
using System.Windows;
using System.Windows.Media;

namespace Relay
{
    // X and Y locate the crop within the available travel, in image space.
    // Store fractions so the subject stays in frame across resizes and DPI changes.
    public sealed class PictureFrame
    {
        public double Zoom=1, X=.5, Y=.5;

        internal static double Bound(double value,double low,double high){
            return double.IsNaN(value)?(low+high)*.5:Math.Max(low,Math.Min(high,value));
        }
        internal PictureFrame Copy(){
            return new PictureFrame{Zoom=Bound(Zoom,1,4),X=Bound(X,0,1),Y=Bound(Y,0,1)};
        }
        internal Rect Window(double ratio){
            double w=Math.Min(1,ratio)/Zoom, h=Math.Min(1,1/ratio)/Zoom;
            return new Rect(X*(1-w),Y*(1-h),w,h);
        }
        static double Travel(double start,double length){
            return length>=1-1e-8?.5:Bound(start/(1-length),0,1);
        }
        internal void Pan(Rect start,double dx,double dy){
            X=Travel(start.X-dx*start.Width,start.Width);
            Y=Travel(start.Y-dy*start.Height,start.Height);
        }
        internal void Scale(double ratio,double amount,double cx,double cy){
            var old=Window(ratio);
            Zoom=Bound(amount,1,4);
            var next=Window(ratio);
            X=Travel(old.X+(old.Width-next.Width)*cx,next.Width);
            Y=Travel(old.Y+(old.Height-next.Height)*cy,next.Height);
        }
        internal static PictureFrame FromDefault(double ratio,Rect source){
            var frame=new PictureFrame();
            var full=frame.Window(ratio);
            frame.Zoom=Bound(Math.Max(full.Width/source.Width,full.Height/source.Height),1,4);
            var crop=frame.Window(ratio);
            frame.X=Travel(source.X+(source.Width-crop.Width)/2,crop.Width);
            frame.Y=Travel(source.Y+(source.Height-crop.Height)/2,crop.Height);
            return frame;
        }
    }

    internal sealed partial class Artwork
    {
        internal string FrameKey(bool mini){return Id+(mini?"/mini":"/overview");}
        internal PictureFrame ReadFrame(Prefs prefs,bool mini){
            PictureFrame value;
            return prefs.Frames.TryGetValue(FrameKey(mini),out value)&&value!=null?value.Copy():null;
        }
        internal double FrameRatio(double width,double height){
            return Math.Max(width,1)/Math.Max(height,1)*Image.PixelHeight/Image.PixelWidth;
        }
        internal PictureFrame DefaultFrame(double ratio,bool mini){
            return PictureFrame.FromDefault(ratio,Cover(mini).Viewbox);
        }
        internal ImageBrush Banner(Prefs prefs,FrameworkElement host,bool mini=false){
            var brush=Cover(mini);
            var frame=ReadFrame(prefs,mini);
            if(frame==null&&!IsLocal)return brush;
            if(frame==null)frame=new PictureFrame();
            brush.Stretch=Stretch.Fill;
            if(mini){
                // The desktop widget has fixed dimensions and reuses its header Grid.
                brush.Viewbox=frame.Window(FrameRatio(Math.Min(Mini.ArtWidth,SystemParameters.WorkArea.Width),Mini.ArtHeight));
                return brush;
            }
            Action reframe=delegate{
                if(host.ActualWidth>0&&host.ActualHeight>0)
                    brush.Viewbox=frame.Window(FrameRatio(host.ActualWidth,host.ActualHeight));
            };
            reframe();
            host.SizeChanged+=delegate{reframe();};
            return brush;
        }
    }
}
