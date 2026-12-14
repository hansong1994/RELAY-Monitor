using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    // An isolated, non-interactive survey layer. The field and all isolines are
    // constructed once. Layout changes only scale the cached WPF drawing.
    internal sealed class Contours : FrameworkElement
    {
        private const int W = 1184, H = 812, Pitch = 5, Pad = 10;
        private const int Nx = (W + 2 * Pad) / Pitch + 2, Ny = (H + 2 * Pad) / Pitch + 2;
        internal static ImageBrush BandElevation {get;private set;}
        internal static ImageBrush Elevation {get;private set;}
        internal static System.Windows.Media.Media3D.Point4D TextureCoords{
            get{return new System.Windows.Media.Media3D.Point4D(
                W/(double)(Pitch*Nx),H/(double)(Pitch*Ny),(Pad/(double)Pitch+.5)/Nx,(Pad/(double)Pitch+.5)/Ny);}
        }
        internal static int Density {get;private set;}
        private static DrawingBrush Map;
        internal static DrawingBrush TaskbarTexture {get;private set;}
        static readonly Dictionary<int,DrawingBrush[]> maps=new Dictionary<int,DrawingBrush[]>();
        int drawnDensity;
        static Contours(){ SetDensity(60); }
        internal static void SetDensity(int value)
        {
            int level=value==35||value==100?value:60;
            if(Density==level)return;
            Density=level;
            DrawingBrush[] pair;
            if(!maps.TryGetValue(level,out pair)){
                pair=new[]{Build(),BuildBand()};maps[level]=pair;
            }
            Map=pair[0];TaskbarTexture=pair[1];
        }
        internal void SyncDensity()
        {
            if(drawnDensity!=Density){drawnDensity=Density;InvalidateVisual();}
        }

        public Contours()
        {
            IsHitTestVisible = false;
            Focusable = false;
            ClipToBounds = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth > 0 && ActualHeight > 0)
                dc.DrawRectangle(Map, null, new Rect(0, 0, ActualWidth, ActualHeight));
        }

        // Trace an independent strip at taskbar scale. A compressed panel map
        // would collapse the small closed contours into horizontal scratches.
        private static DrawingBrush BuildBand()
        {
            var heights = new double[Nx * Ny];
            for (int j=0;j<Ny;j++)
            for (int i=0;i<Nx;i++)
            {
                double x=i*Pitch-Pad,y=j*Pitch-Pad;
                if(y>245)continue;
                double u=x+Noise(x/51,y/50,91)*14+Noise(x/21,y/16,18)*3;
                double v=y+Noise(x/69,y/53,51)*11+Noise(x/26,y/22,43)*4;
                heights[j*Nx+i]=.14*Noise(u/55,v/42,37)+.05*Noise(u/27,v/33,21)
                    +1.34*Ridge(u,v,103,69,124,76,.42)
                    -.92*Ridge(u,v,271,139,104,66,-.49)
                    +1.26*Ridge(u,v,406,96,110,69,-.24)
                    -.86*Ridge(u,v,608,46,136,87,.45)
                    +1.17*Ridge(u,v,773,136,144,64,-.53)
                    -.85*Ridge(u,v,950,56,118,80,.31)
                    +1.31*Ridge(u,v,1118,96,109,71,.47);
            }
            if(BandElevation==null)BandElevation=EncodeHeights(heights);
            var fine=new StreamGeometry();var index=new StreamGeometry();
            using(var thin=fine.Open())using(var thick=index.Open())
                new Survey(heights).Trace(thin,thick);
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open()){
                // Paired light and dark strokes stay readable over either glass tint.
                dc.PushTransform(new TranslateTransform(0,1.25));
                dc.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromArgb(98,248,252,255)),1.28),fine);
                dc.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromArgb(151,253,254,255)),1.65),index);
                dc.Pop();
                dc.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromArgb(116,25,40,45)),1.36),fine);
                dc.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromArgb(161,21,35,40)),1.92),index);
            }
            var brush=new DrawingBrush(drawing){
                ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(103,49,1015,80),
                ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,710.5,56),
                TileMode=TileMode.FlipXY,Stretch=Stretch.Fill
            };
            RenderOptions.SetCachingHint(brush,CachingHint.Cache);
            brush.Freeze();return brush;
        }

        // The vector strokes and refractive normals share the same terrain.
        private static ImageBrush EncodeHeights(double[] heights){
            var pixels=new byte[Nx*Ny*4];
            for(int p=0;p<heights.Length;p++){
                double level=(heights[p]-.055)/.115;
                int value=(int)Math.Max(0,Math.Min(65025,Math.Round((level+12)*65025/32)));
                pixels[4*p+2]=(byte)(value/255);
                pixels[4*p+1]=(byte)(value%255);
                pixels[4*p+3]=255;
            }
            var heightMap=BitmapSource.Create(Nx,Ny,96,96,PixelFormats.Pbgra32,null,pixels,Nx*4);
            heightMap.Freeze();
            var result=new ImageBrush(heightMap){Stretch=Stretch.Fill};
            result.Freeze();return result;
        }

        private static DrawingBrush Build()
        {
            var heights = new double[Nx * Ny];
            for (int j = 0; j < Ny; j++)
                for (int i = 0; i < Nx; i++)
                    heights[j * Nx + i] = Terrain(i * Pitch - Pad, j * Pitch - Pad);
            if(Elevation==null)Elevation=EncodeHeights(heights);
            var minor = new StreamGeometry();
            var major = new StreamGeometry();
            using (var thin = minor.Open())
            using (var thick = major.Open())
                new Survey(heights).Trace(thin, thick);
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open())
            {
                dc.DrawGeometry(null, new Pen(Fade(56), .83), minor);
                dc.DrawGeometry(null, new Pen(Fade(91), 1.20), major);
                Mark(dc, 192, 100, true);
                Mark(dc, 461, 225, false);
                Mark(dc, 968, 117, true);
                Mark(dc, 1152, 426, false);
                Mark(dc, 62, 565, false);
                Mark(dc, 166, 724, true);
                Mark(dc, 712, 752, false);
                Mark(dc, 1033, 679, true);
            }
            var brush = new DrawingBrush(drawing)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, W, H),
                Stretch = Stretch.Fill
            };
            RenderOptions.SetCachingHint(brush, CachingHint.Cache);
            RenderOptions.SetCacheInvalidationThresholdMinimum(brush, .7);
            RenderOptions.SetCacheInvalidationThresholdMaximum(brush, 1.5);
            brush.Freeze();
            return brush;
        }

        private static Brush Fade(byte alpha)
        {
            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, RadiusX = 620, RadiusY = 383,
                Center = new Point(592, 394), GradientOrigin = new Point(592, 394)
            };
            foreach (double t in new double[] { 0, .31, .60, .83, 1 })
            {
                byte a = (byte)Math.Round(alpha * (.095 + .905 * t * t));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(a, 39, 53, 59), t));
            }
            return brush;
        }

        private static void Mark(DrawingContext dc, int x, int y, bool datum)
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)(datum ? 99 : 76), 39, 53, 59));
            var pen = new Pen(brush, 1);
            double l = datum ? 9 : 5, g = datum ? 2.5 : 0;
            var pt = new Point(x + .5, y + .5);
            if (datum) dc.DrawEllipse(null, pen, pt, 5.5, 5.5);
            for (int i = -1; i <= 1; i += 2)
            {
                dc.DrawLine(pen, new Point(pt.X + g * i, pt.Y), new Point(pt.X + l * i, pt.Y));
                dc.DrawLine(pen, new Point(pt.X, pt.Y + g * i), new Point(pt.X, pt.Y + l * i));
            }
        }

        // Warped ridges and saddles share one continuous elevation field rather
        // than drawing each contour independently. The centre is a lower plain.
        private static double Terrain(double x, double y)
        {
            double u = x + 44 * Noise(x / 134, y / 105, 3) + 10 * Noise(x / 48, y / 39, 9);
            double v = y + 35 * Noise(x / 106, y / 129, 19) + 9 * Noise(x / 42, y / 45, 23);
            double z = .21 * Noise(u / 140, v / 116, 37)
                     + .080 * Noise(u / 65, v / 52, 71)
                     + .031 * Noise(u / 26, v / 23, 85);
            z += 1.38 * Ridge(u, v, 175, 94, 237, 146, .40);
            z += .68 * Ridge(u, v, 430, 178, 200, 108, -.35);
            z -= .63 * Ridge(u, v, 99, 326, 247, 118, -.36);
            z += .75 * Ridge(u, v, 691, 3, 342, 151, -.24);
            z += 1.64 * Ridge(u, v, 1019, 114, 189, 143, -.43);
            z += .78 * Ridge(u, v, 1234, 313, 148, 199, -.72);
            z -= .79 * Ridge(u, v, 1044, 427, 228, 150, -.45);
            z += 1.31 * Ridge(u, v, 1075, 691, 216, 152, -.66);
            z += .88 * Ridge(u, v, 883, 827, 275, 116, -.25);
            z -= .86 * Ridge(u, v, 621, 738, 181, 124, .48);
            z += 1.55 * Ridge(u, v, 147, 740, 210, 171, -.44);
            z += .63 * Ridge(u, v, 17, 517, 160, 227, .38);
            return z;
        }

        private static double Ridge(double x, double y, double cx, double cy, double w, double h, double lean)
        {
            x -= cx; y -= cy;
            double a = (x + y * lean) / w, b = (y - x * lean) / h;
            return Math.Exp(-(a * a + b * b));
        }

        private static double Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint p = (uint)x * 0x9e3779b9u ^ (uint)y * 0x85ebca6bu ^ (uint)seed * 0xc2b2ae35u;
                p ^= p >> 16; p *= 0x7feb352du; p ^= p >> 15; p *= 0x846ca68bu; p ^= p >> 16;
                return p / 2147483648.0 - 1;
            }
        }

        private static double Noise(double x, double y, int seed)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            x -= i; y -= j;
            x *= x * (3 - 2 * x);
            y *= y * (3 - 2 * y);
            double a = Hash(i, j, seed) * (1 - x) + Hash(i + 1, j, seed) * x;
            double b = Hash(i, j + 1, seed) * (1 - x) + Hash(i + 1, j + 1, seed) * x;
            return a + (b - a) * y;
        }

        // Marching squares with shared grid-edge IDs. Each intersection has at
        // most two neighbours, so strokes join continuously, even at saddles.
        private sealed class Survey
        {
            private readonly double[] heights;
            private readonly int[] first = new int[2 * Nx * Ny], second = new int[2 * Nx * Ny];
            private readonly List<int> active = new List<int>();
            private readonly List<Point> line = new List<Point>();
            private double level;

            internal Survey(double[] source) { heights = source; }

            internal void Trace(StreamGeometryContext thin, StreamGeometryContext thick)
            {
                for (int index = -10; index <= 18; index++)
                {
                    level = .055 + index * .115 * (100d/Density);
                    for (int y = 0; y < Ny - 1; y++)
                        for (int x = 0; x < Nx - 1; x++)
                            Cell(y * Nx + x);
                    var pen = index % 4 == 0 ? thick : thin;
                    foreach (int edge in active)
                        if (first[edge] != 0 && second[edge] == 0) Stroke(edge, pen);
                    foreach (int edge in active)
                        if (first[edge] != 0) Stroke(edge, pen);
                    active.Clear();
                }
            }

            private void Cell(int i)
            {
                double a = heights[i] - level, b = heights[i + 1] - level;
                double c = heights[i + Nx + 1] - level, d = heights[i + Nx] - level;
                int key = (a > 0 ? 1 : 0) | (b > 0 ? 2 : 0) | (c > 0 ? 4 : 0) | (d > 0 ? 8 : 0);
                int top = i * 2, left = top + 1, right = top + 3, bottom = top + Nx * 2;
                switch (key)
                {
                    case 1: case 14: Pair(top, left); break;
                    case 2: case 13: Pair(top, right); break;
                    case 3: case 12: Pair(left, right); break;
                    case 4: case 11: Pair(right, bottom); break;
                    case 6: case 9: Pair(top, bottom); break;
                    case 7: case 8: Pair(left, bottom); break;
                    case 5: case 10:
                        if (a * c > b * d) { Pair(top, right); Pair(left, bottom); }
                        else { Pair(top, left); Pair(right, bottom); }
                        break;
                }
            }

            private void Pair(int a, int b)
            {
                if (first[a] == 0) { active.Add(a); first[a] = b + 1; } else second[a] = b + 1;
                if (first[b] == 0) { active.Add(b); first[b] = a + 1; } else second[b] = a + 1;
            }

            private Point Crossing(int id)
            {
                int i = id >> 1;
                bool vertical = (id & 1) != 0;
                double t = (level - heights[i]) / (heights[i + (vertical ? Nx : 1)] - heights[i]);
                return new Point((i % Nx + (vertical ? 0 : t)) * Pitch - Pad,
                    (i / Nx + (vertical ? t : 0)) * Pitch - Pad);
            }

            private static Point Mid(Point p, Point q) { return new Point((p.X + q.X) * .5, (p.Y + q.Y) * .5); }

            private void Stroke(int start, StreamGeometryContext pen)
            {
                line.Clear();
                int previous = -1, edge = start;
                do
                {
                    Point point = Crossing(edge);
                    if (line.Count == 0 || (point - line[line.Count - 1]).LengthSquared >= 10) line.Add(point);
                    int next = first[edge] - 1;
                    if (next == previous) next = second[edge] - 1;
                    first[edge] = second[edge] = 0;
                    previous = edge;
                    edge = next;
                } while (edge >= 0 && edge != start);
                bool loop = edge == start;
                int count = line.Count;
                if (count < 2 || (loop && count < 9)) return;
                pen.BeginFigure(loop ? Mid(line[count - 1], line[0]) : line[0], false, loop);
                for (int i = loop ? 0 : 1; i < count - 1; i++)
                    pen.QuadraticBezierTo(line[i], Mid(line[i], line[i + 1]), true, true);
                if (loop) pen.QuadraticBezierTo(line[count - 1], Mid(line[count - 1], line[0]), true, true);
                else pen.LineTo(line[count - 1], true, true);
            }
        }
    }
}
