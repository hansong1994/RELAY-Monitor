using System;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Data;
using System.Globalization;

namespace Relay
{
    internal sealed class LogoContrast : IValueConverter
    {
        internal static readonly LogoContrast Shared=new LogoContrast();
        // Keep the fill exact. Only add a narrow rim when the dark title
        // ribbon would otherwise conceal the mark.
        public object Convert(object value,Type targetType,object parameter,CultureInfo culture){
            double light=LogoIcon.Luminance((Color)value);
            if(light>=.18)return null;
            var shadow=new DropShadowEffect{Color=Colors.White,ShadowDepth=0,BlurRadius=3.0,
                Opacity=Math.Min(.96,(.18-light)*8)};
            shadow.Freeze();return shadow;
        }
        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture){
            throw new NotSupportedException();
        }
    }

    // HSB (HSV) in sRGB. Save the user's H, S and B rather than converting
    // RGB back to HSV so the hue is retained for black and neutral greys.
    internal static class LogoColor
    {
        internal const double DefaultH=51.6, DefaultS=84.3, DefaultB=100;
        internal static double Limit(double number,double maximum,double fallback){
            if(double.IsNaN(number)||double.IsInfinity(number))return fallback;
            return Math.Round(Math.Max(0,Math.Min(maximum,number)),1,MidpointRounding.AwayFromZero);
        }
        static byte Channel(double fraction){
            return (byte)Math.Round(fraction*255,MidpointRounding.AwayFromZero);
        }
        internal static Color Hsb(double h,double s,double b){
            h=(h%360)/60;
            double v=b/100,low=v*(1-s/100),middle=low+(v-low)*(1-Math.Abs(h%2-1));
            byte hi=Channel(v),lo=Channel(low),mid=Channel(middle);
            switch((int)h){
                case 0:return Color.FromRgb(hi,mid,lo);
                case 1:return Color.FromRgb(mid,hi,lo);
                case 2:return Color.FromRgb(lo,hi,mid);
                case 3:return Color.FromRgb(lo,mid,hi);
                case 4:return Color.FromRgb(mid,lo,hi);
                default:return Color.FromRgb(hi,lo,mid);
            }
        }
        internal static Color From(Prefs settings){
            return Hsb(settings.LogoHue,settings.LogoSaturation,settings.LogoBrightness);
        }
    }
}
