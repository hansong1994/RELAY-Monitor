using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Relay
{
    internal sealed partial class Mini
    {
        internal sealed partial class ExtraTiles
        {
            // Vector icons scale with the card on mixed-DPI desktops. The sun
            // and moon follow the displayed clock, not a second weather query.
            static UIElement WeatherIcon(string state, bool night)
            {
                bool snow = state.Contains("雪") || state.Contains("霜");
                bool thunder = state.Contains("雷");
                bool rain = state.Contains("雨") || thunder;
                bool haze = state.Contains("雾");
                bool partly = state.Contains("云");
                bool cloud = partly || rain || snow || haze || state.Contains("阴");
                bool clear = state.Contains("晴") || partly;
                if (!clear && !cloud)
                {
                    var settings = Label("\uE713", 26, Mist, Icons, false);
                    settings.HorizontalAlignment = HorizontalAlignment.Center;
                    return settings;
                }
                var g = new DrawingGroup();
                using (var dc = g.Open())
                {
                    dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,58,48));
                    if (clear)
                    {
                        dc.PushTransform(new TranslateTransform(cloud ? 37 : 29,cloud ? 17 : 24));
                        if (night)
                        {
                            dc.DrawGeometry(Gold,null,Geometry.Parse("M4,-14 A14,14 0 1 0 14,6 A14,14 0 0 1 4,-14 Z"));
                            dc.DrawGeometry(Brushes.White,null,Geometry.Parse("M13,-14 L14,-10 18,-9 14,-8 13,-4 12,-8 8,-9 12,-10 Z"));
                        }
                        else
                        {
                            double r = cloud ? 9 : 13;
                            dc.DrawEllipse(Gold,null,new Point(),r,r);
                            var ray = new Pen(Gold,2.4) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round };
                            for(int i=0;i<8;i++)
                            {
                                dc.PushTransform(new RotateTransform(i*45));
                                dc.DrawLine(ray,new Point(0,r+4),new Point(0,r+7));
                                dc.Pop();
                            }
                        }
                        dc.Pop();
                    }
                    if (cloud)
                    {
                        var shape = Geometry.Parse("M14,33 C0,33 2,15 13,15 C16,0 37,1 40,13 C55,12 58,33 43,33 Z");
                        var shade = new LinearGradientBrush(Colors.White,Color.FromRgb(187,211,226),82);
                        dc.PushTransform(new TranslateTransform(0,partly ? 9 : rain || snow || haze ? 0 : 4));
                        dc.DrawGeometry(shade,new Pen(Fixed(0xb0ffffff),1.1),shape);
                        dc.Pop();
                        var marks = new Pen(thunder ? Gold : Mist,2.6) {StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                        if (thunder)
                            dc.DrawGeometry(Gold,null,Geometry.Parse("M27,25 H36 L30,34 H36 L21,48 L25,38 H20 Z"));
                        else if (snow)
                            for(int i=0;i<3;i++) dc.DrawEllipse(Mist,null,new Point(17+i*12,i==1 ? 44 : 39),2.5,2.5);
                        else if (rain)
                            dc.DrawGeometry(null,marks,Geometry.Parse("M20,37 L16,43 M31,37 L26,45 M42,37 L38,43"));
                        else if (haze)
                            dc.DrawGeometry(null,marks,Geometry.Parse("M9,38 H40 M22,44 H49"));
                    }
                }
                g.Freeze();
                return new Image { Source = new DrawingImage(g) };
            }
        }
    }
}
