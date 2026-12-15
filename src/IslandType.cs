using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Relay
{
    // The title, values and units share the same alphabetic baseline. A single
    // fit scale preserves that baseline when a compact layout needs extra room.
    internal sealed class IslandType : FrameworkElement
    {
        static readonly Typeface latin=new Typeface(new FontFamily("Bahnschrift, Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.Medium,FontStretches.Normal);
        static readonly Typeface han=new Typeface(new FontFamily("Microsoft YaHei UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        static readonly Brush white=Brushes.White;
        static readonly Brush sub=new SolidColorBrush(Color.FromRgb(222,225,225));
        static readonly Brush placeInk=new SolidColorBrush(Color.FromRgb(255,241,136));
        static readonly Pen arrow=new Pen(white,1.85){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        static readonly Pen divider=new Pen(new SolidColorBrush(Color.FromArgb(100,240,243,244)),1);
        static IslandType(){sub.Freeze();placeInk.Freeze();arrow.Freeze();divider.Freeze();}
        IslandReading reading;
        readonly DrawingGroup line=new DrawingGroup();
        internal const double Baseline=26.8;
        internal IslandType(){
            Width=261;Height=40;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            TextOptions.SetTextHintingMode(this,TextHintingMode.Fixed);
        }
        internal void Update(IslandReading next){
            if(reading!=null&&reading.Key==next.Key&&reading.Label==next.Label&&reading.Left==next.Left&&
                reading.Small==next.Small&&reading.Right==next.Right&&reading.Unit==next.Unit)return;
            reading=next;Compose();InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc){dc.DrawDrawing(line);}
        FormattedText Part(string s,double size,Brush ink){
            if(string.IsNullOrEmpty(s))return null;
            bool chinese=s[0]>=0x4e00&&s[0]<=0x9fff;
            return new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                chinese?han:latin,size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        static double Len(FormattedText part){return part==null?0:part.WidthIncludingTrailingWhitespace;}
        static void Write(DrawingContext dc,FormattedText text,double x,double baseline=Baseline){
            if(text==null)return;
            // CJK glyphs descend below their Latin baseline. Align their ink
            // edge with the numerals, rather than the extra descent of the font.
            double bottom=text.Baseline;
            if(text.Text.Length>0&&text.Text[0]>=0x4e00&&text.Text[0]<=0x9fff){
                var ink=text.BuildGeometry(new Point()).Bounds;
                if(!ink.IsEmpty)bottom=ink.Bottom;
            }
            dc.DrawText(text,new Point(x,baseline-bottom));
        }
        static void Arrow(DrawingContext dc,double x,bool up){
            double head=up?13.2:26.6,tail=up?26.6:13.2;
            dc.DrawLine(arrow,new Point(x+6,tail),new Point(x+6,head));
            dc.DrawLine(arrow,new Point(x+1.5,head+(up?4.5:-4.5)),new Point(x+6,head));
            dc.DrawLine(arrow,new Point(x+10.5,head+(up?4.5:-4.5)),new Point(x+6,head));
        }
        void Clock(){
            var place=Part(reading.Small,16,placeInk);
            string stamp=reading.Label;
            if(place!=null&&stamp.Length==10)stamp=stamp.Substring(5);
            var date=Part(stamp,place==null?16.5:17.5,sub);
            var time=Part(reading.Left,20,white);
            string summary=reading.Right;
            int degrees=summary.LastIndexOf("°C",StringComparison.Ordinal);
            int split=degrees<0?-1:summary.LastIndexOf(' ',degrees);
            var weather=Part(split>0?summary.Substring(0,split):summary,16,white);
            var temperature=split>0?Part(summary.Substring(split+1),17,white):null;
            // Keep the date and clock anchored even when long names need a
            // second line in the weather column. Preserve the full temperature.
            double first=place==null?81.5:48.5,second=first+63;
            double space=Width-second-6;
            double clockScale=Math.Min(1,Math.Min((first-9)/Len(date),(second-first-16)/Len(time)));
            double cityWidth=place==null?0:Len(place)+9;
            double tempWidth=temperature==null?0:5+Len(temperature);
            bool stacked=place!=null&&(cityWidth+Len(weather)+tempWidth)*.91>space;
            if(stacked){
                place.SetFontSize(14);
                place.MaxLineCount=1;place.MaxTextWidth=space;
                place.Trimming=TextTrimming.CharacterEllipsis;
                cityWidth=0;
                weather.SetFontSize(14.5);
                if(temperature!=null){
                    temperature.SetFontSize(15.5);
                    tempWidth=5+Len(temperature);
                }
            }
            double weatherScale=Math.Min(1,Math.Max(.85,space/(cityWidth+Len(weather)+tempWidth)));
            if((cityWidth+Len(weather)+tempWidth)*weatherScale>space){
                weather.MaxLineCount=1;weather.MaxTextWidth=Math.Max(12,space/weatherScale-tempWidth);
                weather.Trimming=TextTrimming.CharacterEllipsis;
                weatherScale=Math.Min(weatherScale,space/(cityWidth+Len(weather)+tempWidth));
            }
            using(var dc=line.Open()){
                dc.DrawLine(divider,new Point(first,13),new Point(first,27));
                dc.DrawLine(divider,new Point(second,13),new Point(second,27));
                dc.PushTransform(new ScaleTransform(clockScale,clockScale,0,Baseline));
                Write(dc,date,0);
                Write(dc,time,(first+second)/(2*clockScale)-Len(time)/2);
                dc.Pop();
                double middle=(second+Width)/2;
                double left=middle-(cityWidth+Len(weather)+tempWidth)/2;
                double baseline=stacked?34:Baseline;
                if(stacked)Write(dc,place,middle-Len(place)/2,16.5);
                dc.PushTransform(new ScaleTransform(weatherScale,weatherScale,middle,baseline));
                if(!stacked)Write(dc,place,left);
                Write(dc,weather,left+cityWidth,baseline);
                Write(dc,temperature,left+cityWidth+Len(weather)+5,baseline);
                dc.Pop();
            }
        }
        void Peripheral(){
            var tag=Part(reading.Label,16,placeInk);
            var device=Part(reading.Left,17.5,white);
            var state=Part(reading.Small,13,placeInk);
            var value=Part(reading.Right,21,white);
            var unit=Part(reading.Unit,14,sub);
            // Protect the percentage and charging state when a Bluetooth name
            // is long. Only the name shrinks or ellipsizes, never the readout.
            double split=Math.Max(40.5,Len(tag)+8.5);
            double start=split+9;
            double unitAt=Width-Len(unit);
            double numberAt=unitAt-Len(value)-(unit==null?0:5);
            double stateAt=numberAt-(state==null?0:Len(state)+8);
            double space=Math.Max(12,stateAt-start-8);
            if(device!=null&&Len(device)>space){
                device.SetFontSize(Math.Max(14,17.5*space/Len(device)));
                device.MaxLineCount=1;
                device.MaxTextWidth=space;
                device.Trimming=TextTrimming.CharacterEllipsis;
            }
            using(var dc=line.Open()){
                Write(dc,tag,0);
                dc.DrawLine(divider,new Point(split,13),new Point(split,27));
                Write(dc,device,start);
                Write(dc,state,stateAt);
                Write(dc,value,numberAt);Write(dc,unit,unitAt);
            }
        }
        void Compose(){
            var r=reading;
            if(r.Key=="weather"){Clock();return;}
            if(IslandReading.Category(r.Key)=="peripherals"){Peripheral();return;}
            bool net=r.Key=="net";
            var tag=Part(net?"":r.Label,18,white);
            var value=Part(r.Left,r.Left.Length>0&&r.Left[0]>=0x4e00?16:20,white);
            var extra=Part(r.Small,14,sub);
            var right=Part(net&&r.Right.StartsWith("↑ ")?r.Right.Substring(2):r.Right,20,white);
            var unit=Part(r.Unit,14,sub);
            double numberAt=net?21:tag==null?0:Math.Max(51,Len(tag)+9);
            double extraAt=numberAt+Len(value)+(r.Small=="°C"?3:6);
            double leftWidth=extra==null?numberAt+Len(value):extraAt+Len(extra);
            double unitWidth=Len(unit);
            double rightWidth=Len(right)+(unit==null?0:6+unitWidth)+(net?21:0);
            double scale=Math.Min(1,Width/(leftWidth+13+rightWidth));
            double span=Width/scale;
            using(var dc=line.Open()){
                dc.PushTransform(new ScaleTransform(scale,scale,0,20));
                if(net)Arrow(dc,0,false);else Write(dc,tag,0);
                Write(dc,value,numberAt);Write(dc,extra,extraAt);
                if(net)Arrow(dc,span-rightWidth,true);
                Write(dc,right,span-rightWidth+(net?21:0));Write(dc,unit,span-unitWidth);
                dc.Pop();
            }
        }
    }
}
