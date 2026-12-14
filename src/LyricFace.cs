using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Relay
{
    internal sealed class LyricFace : Grid
    {
        internal readonly IslandMaterial Surface = new IslandMaterial();
        const double Span = 274, Pad = 6;
        static readonly Brush Gold = Paint(255,240,237,55), Warm = Paint(255,255,241,151);
        static readonly Brush Shadow = Paint(145,12,15,17), Dim = Paint(255,221,225,224);
        static readonly Brush Feather = Fade();
        static readonly char[] Breaks = {'\r','\n','\t','\u2028','\u2029'};
        readonly Mark emblem = new Mark();
        readonly Grid viewport = new Grid { Width = Span, ClipToBounds = true };
        readonly Canvas words = new Canvas { Width = Span, Height = IslandFace.H };
        readonly TranslateTransform slide = new TranslateTransform();
        readonly Line main = new Line(), sub = new Line();
        string first, second;
        bool track, motion;

        static Brush Paint(byte a, byte r, byte g, byte b)
        {
            var ink = new SolidColorBrush(Color.FromArgb(a,r,g,b));
            ink.Freeze(); return ink;
        }
        static Brush Fade()
        {
            var fade = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, EndPoint = new Point(Span,0) };
            fade.GradientStops.Add(new GradientStop(Colors.Transparent,0));
            fade.GradientStops.Add(new GradientStop(Colors.White,Pad/Span));
            fade.GradientStops.Add(new GradientStop(Colors.White,1-Pad/Span));
            fade.GradientStops.Add(new GradientStop(Colors.Transparent,1));
            fade.Freeze(); return fade;
        }

        internal LyricFace()
        {
            Width = IslandFace.W; Height = IslandFace.H; UseLayoutRounding = false;
            Children.Add(Surface);
            Children.Add(emblem);
            words.RenderTransform = slide;
            words.Children.Add(main); words.Children.Add(sub);
            viewport.Children.Add(words); Children.Add(viewport);
            TextOptions.SetTextFormattingMode(words,TextFormattingMode.Ideal);
            TextOptions.SetTextHintingMode(words,TextHintingMode.Fixed);
            IsVisibleChanged += delegate { Playback(false); };
        }

        static string Clean(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            value = value.Trim();
            if (value.IndexOfAny(Breaks) < 0) return value;
            return string.Join(" ",value.Split(Breaks,StringSplitOptions.RemoveEmptyEntries));
        }

        internal void Display(string text, string translation, bool isTrack, bool animate)
        {
            text = Clean(text); translation = Clean(translation);
            if (text.Length == 0) { text = translation; translation = ""; }
            if (translation == text) translation = "";
            bool changed = first != text || second != translation || track != isTrack;
            if (!changed && animate == motion) return;
            bool enter = changed && !string.IsNullOrEmpty(first) && text.Length > 0;
            motion = animate;
            if (changed)
            {
                first = text; second = translation; track = isTrack;
                bool pair = second.Length > 0;
                emblem.Visibility = first.Length > 0 ? Visibility.Visible : Visibility.Hidden;
                emblem.Track = track;
                main.Set(first,pair ? 11 : 20,pair ? 15 : 17.5,pair ? 13 : 14,track ? Warm : Brushes.White);
                sub.Set(second,28.8,13,11.8,track ? Dim : Warm);
                viewport.OpacityMask = main.Long || sub.Long ? Feather : null;
                AutomationProperties.SetName(this,pair ? first + "\n" + second : first);
            }
            Playback(enter);
        }

        void Playback(bool enter)
        {
            bool run = IsVisible && motion && SystemParameters.ClientAreaAnimation;
            main.Scroll(run,IsVisible); sub.Scroll(run,IsVisible);
            slide.BeginAnimation(TranslateTransform.YProperty,null);
            words.BeginAnimation(OpacityProperty,null);
            if (!enter || !run) return;
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(8,0,TimeSpan.FromMilliseconds(175))
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            words.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(140))
                { FillBehavior = FillBehavior.Stop });
        }

        // Each line is typeset once per change. The compositor moves its cached
        // drawing only while there is unread text beyond the viewport.
        sealed class Line : FrameworkElement
        {
            static readonly Typeface Font = new Typeface(
                new FontFamily("Segoe UI, Microsoft YaHei UI, Yu Gothic UI, Malgun Gothic, Segoe UI Symbol"),
                FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
            readonly TranslateTransform pan = new TranslateTransform();
            readonly DrawingGroup drawing = new DrawingGroup();
            double travel;
            AnimationClock scroll;
            internal bool Long { get { return travel > .5; } }
            internal Line() { Height = IslandFace.H; Width = Span; RenderTransform = pan; }

            internal void Set(string text, double center, double size, double minimum, Brush color)
            {
                Scroll(false,false);
                travel = 0;
                InvalidateVisual();
                using (var dc = drawing.Open())
                {
                    if (text.Length == 0) return;
                    double budget = Span - Pad * 2;
                    var line = new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                        Font,size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    if (line.Width > budget) line.SetFontSize(Math.Max(minimum,size * budget / line.Width));
                    travel = Math.Max(0,line.Width - budget);
                    double x = Math.Max(Pad,(Span-line.Width)/2);
                    double y = center - (line.Height + line.OverhangAfter - line.Extent/2);
                    line.SetForegroundBrush(Shadow);
                    dc.DrawText(line,new Point(x,y+1));
                    line.SetForegroundBrush(color);
                    dc.DrawText(line,new Point(x,y));
                }
            }

            internal void Scroll(bool run, bool keep)
            {
                if (!keep)
                {
                    if (scroll == null) return;
                    pan.ApplyAnimationClock(TranslateTransform.XProperty,null);
                    scroll.Controller.Remove();
                    scroll = null;
                }
                else if (scroll != null)
                {
                    if (run) scroll.Controller.Resume();
                    else scroll.Controller.Pause();
                }
                else if (run && Long)
                {
                    var move = new DoubleAnimation(0,-travel,TimeSpan.FromSeconds(Math.Min(9,Math.Max(.9,travel/68))))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(480),
                        AccelerationRatio = .08, DecelerationRatio = .12,
                        FillBehavior = FillBehavior.HoldEnd
                    };
                    scroll = (AnimationClock)move.CreateClock(true);
                    pan.ApplyAnimationClock(TranslateTransform.XProperty,scroll);
                }
            }

            protected override void OnRender(DrawingContext dc) { dc.DrawDrawing(drawing); }
        }

        sealed class Mark : FrameworkElement
        {
            static readonly Brush Disc = Paint(142,24,26,27);
            static readonly Pen Rim = new Pen(Paint(155,249,246,196),1);
            static readonly Geometry Notes = Geometry.Parse("M15.6,14 L25.5,11.7 V23.2 H23.4 V15.6 L17.7,16.9 V25 H15.6 Z");
            static readonly double[] Bars = { 6,13,19,10,5 };
            static Mark() { Rim.Freeze(); Notes.Freeze(); }
            bool track;
            internal bool Track { set { if (track != value) { track = value; InvalidateVisual(); } } }
            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawEllipse(Disc,Rim,new Point(20,20),13.5,13.5);
                var ink = track ? Brushes.White : Gold;
                dc.DrawGeometry(ink,null,Notes);
                dc.DrawEllipse(ink,null,new Point(14.55,24.8),3.15,2.35);
                dc.DrawEllipse(ink,null,new Point(22.35,22.9),3.15,2.35);
                for (int i = 0; i < Bars.Length; i++)
                {
                    double h = Bars[i] * (track ? .72 : 1);
                    dc.DrawRoundedRectangle(track ? Dim : Gold,null,new Rect(321+i*4.7,20-h/2,2.4,h),1.2,1.2);
                }
            }
        }
    }
}
