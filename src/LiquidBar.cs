using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    // Cached shell and capsule optics. LiveBar uses these same surface normals
    // for the optional live scene. The artwork and highlights work without a feed.
    internal sealed class LiquidBar
    {
        private readonly int refraction, edge, dispersion, highlight, center, relief;
        private readonly double power, band, spectrum, light, body, ridge;
        private BitmapSource shell, contours, strip;
        private Size shellSize, stripSize;
        private double shellScale, stripScale;
        private int stripAlpha = -1;
        private Rect lens;
        private Brush example;
        private int exampleStrength = -1;
        private static int[] tile, normals;
        private static int tileDensity;
        private readonly int density;
        private const int TileW = 2842, TileH = 224;

        internal LiquidBar(int refraction, int edge, int dispersion, int highlight, int center=62, int relief=72)
        {
            density=Contours.Density;
            if(tileDensity!=density){tileDensity=density;tile=null;normals=null;}
            this.refraction = refraction; this.edge = edge;
            this.dispersion = dispersion; this.highlight = highlight;
            this.center = center; this.relief = relief;
            power = Sat(refraction * .01); band = Sat(edge * .01);
            spectrum = Sat(dispersion * .01); light = Sat(highlight * .01);
            body = power * Sat(center * .01);
            ridge = power * Sat(relief * .01);
        }

        internal bool Matches(int r, int e, int d, int h, int center=62, int relief=72)
        {
            return density==Contours.Density && r == refraction && e == edge && d == dispersion && h == highlight &&
                   this.center == center && this.relief == relief;
        }

        internal double Spread(double rim) { return spectrum * (.062 + .248 * Sat(rim * .6)); }
        internal double Bend { get { return power; } }
        internal double Core { get { return body; } }

        // Render the vector artwork once at 2x, including a complete FlipXY repeat.
        private static void EnsureTile()
        {
            if (tile != null) return;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawRectangle(Contours.TaskbarTexture, null, new Rect(0, 0, TileW / 2, TileH / 2));
            var image = new RenderTargetBitmap(TileW, TileH, 192, 192, PixelFormats.Pbgra32);
            image.Render(visual);
            var result = new int[TileW * TileH];
            image.CopyPixels(result, TileW * 4, 0);
            tile = result;
        }

        // Height comes from the actual paired dark and light strokes. Smooth at
        // the size of one DIP, then measure the gradient across either side of
        // each stroke. Both passes wrap the FlipXY tile to avoid seam highlights.
        private static void EnsureNormals()
        {
            if (normals != null) return;
            EnsureTile();
            int n = TileW * TileH;
            var heights = new byte[n];
            var horizontal = new byte[n];
            for (int i = 0; i < n; i++)
                heights[i] = (byte)(((uint)tile[i] >> 24) - ((tile[i] >> 8 & 255) >> 2));
            for (int y = 0; y < TileH; y++)
            {
                int row = y * TileW;
                for (int x = 0; x < TileW; x++)
                {
                    int p = row + x;
                    int a = x < 2 ? p + TileW : p;
                    int b = x >= TileW - 2 ? p - TileW : p;
                    horizontal[p] = (byte)((heights[a - 2] + 4 * heights[x == 0 ? a - 1 : p - 1] +
                        6 * heights[p] + 4 * heights[x == TileW - 1 ? b + 1 : p + 1] + heights[b + 2] + 8) >> 4);
                }
            }
            for (int y = 0; y < TileH; y++)
            {
                int row = y * TileW;
                int a = (y - 2 + TileH) % TileH * TileW, b = (y - 1 + TileH) % TileH * TileW;
                int c = (y + 1) % TileH * TileW, d = (y + 2) % TileH * TileW;
                for (int x = 0; x < TileW; x++)
                    heights[row + x] = (byte)((horizontal[a + x] + 4 * horizontal[b + x] + 6 * horizontal[row + x] +
                                             4 * horizontal[c + x] + horizontal[d + x] + 8) >> 4);
            }
            var result = new int[n];
            for (int y = 0; y < TileH; y++)
            {
                int row = y * TileW;
                int up = (y - 2 + TileH) % TileH * TileW, down = (y + 2) % TileH * TileW;
                for (int x = 0; x < TileW; x++)
                {
                    int p = row + x;
                    int gx = heights[x >= TileW - 2 ? p + 2 - TileW : p + 2] - heights[x < 2 ? p - 2 + TileW : p - 2];
                    int gy = heights[down + x] - heights[up + x];
                    result[p] = (Math.Max(1, Math.Min(255, gx + 128)) << 16) | Math.Max(1, Math.Min(255, gy + 128));
                }
            }
            normals = result;
        }

        private static double Sat(double v) { return v <= 0 ? 0 : v >= 1 ? 1 : v; }
        private static double Pulse(double v) { v = 1 - v * v; return v > 0 ? v * v : 0; }
        private static uint Blend(uint a, uint b, uint t)
        {
            // Interpolate packed premultiplied channels in two 16-bit lanes.
            const uint mask = 0x00ff00ff;
            uint rb = (a & mask) * (256 - t) + (b & mask) * t;
            uint ag = ((a >> 8) & mask) * (256 - t) + ((b >> 8) & mask) * t;
            return ((rb >> 8) & mask) | (ag & 0xff00ff00);
        }

        private static int Sample(double x, double y, int[] texture = null)
        {
            if (texture == null) texture = tile;
            double px = x * 2 - .5, py = y * 2 - .5;
            int u = (int)Math.Floor(px), v = (int)Math.Floor(py);
            uint tx = (uint)((px - u) * 256), ty = (uint)((py - v) * 256);
            if (u >= TileW) u %= TileW;
            if (u < 0) u += TileW;
            if (v >= TileH) v %= TileH;
            if (v < 0) v += TileH;
            int right = u == TileW - 1 ? 0 : u + 1;
            int row = v * TileW, next = v == TileH - 1 ? 0 : row + TileW;
            uint top = Blend((uint)texture[row + u], (uint)texture[row + right], tx);
            if (ty == 0) return (int)top;
            return (int)Blend(top, Blend((uint)texture[next + u], (uint)texture[next + right], tx), ty);
        }

        private static int Refract(double x, double y, double dx, double dy, double split, double coverage)
        {
            if (coverage <= 0) return 0;
            x += dx; y += dy;
            int mid = Sample(x, y);
            int a = (int)((uint)mid >> 24), r = mid >> 16 & 255, g = mid >> 8 & 255, b = mid & 255;
            if (split > .002 && Math.Abs(dx) + Math.Abs(dy) > .25)
            {
                int red = Sample(x + dx * split, y + dy * split);
                int blue = Sample(x - dx * split, y - dy * split);
                int ar = (int)((uint)red >> 24), ab = (int)((uint)blue >> 24);
                int total = Math.Max(a, Math.Max(ar, ab));
                // Resolve RGB displacement into one premultiplied transparent pixel.
                r = (red >> 16 & 255) + (total - ar) / 2;
                g += (total - a) / 2;
                b = (blue & 255) + (total - ab) / 2;
                a = total;
            }
            else if (coverage >= 1) return mid;
            return ((int)(a * coverage) << 24) | ((int)(r * coverage) << 16) |
                   ((int)(g * coverage) << 8) | (int)(b * coverage);
        }

        private struct Ray
        {
            internal double X, Y, Coverage, Interior;
            internal int Glow;
        }

        // The optical axis is to the right of the centre. A shallow, tilted
        // asphere along the long dimension bends wide horizontal features, and
        // the vertical slope gives magnification even on a very short taskbar.
        // The same slopes displace the etched map and the live scene.
        private static void Curve(double x, double y, double w, double h, bool plate,
                                  double weight, ref double dx, ref double dy)
        {
            if (weight <= 0) return;
            double u = 2 * x / w - 1, v = 2 * y / h - 1;
            double bow = 1 - u * u;
            if (plate)
            {
                dx += weight * Math.Min(21, h * .56) * (.89 - .72 * u + .18 * v + .12 * bow);
                dy += weight * h * .24 * (.22 - .92 * v + .28 * u - .18 * bow);
            }
            else
            {
                dx += weight * Math.Min(28, h * .62) * (.91 - .51 * u - .29 * v + .27 * bow);
                dy += weight * h * .28 * (.39 - 1.08 * v - .44 * u + .16 * bow);
            }
        }

        // Keep the central ray identical for the live background and the map.
        // Adding the microscopic normal *after* finding this point keeps the
        // etched ridge itself fixed between its two oppositely refracting faces.
        private static void Pass(ref Ray ray, double x, double y, double w, double h, bool plate,
                                 ref double dx, ref double dy, ref double rim)
        {
            double k = plate ? 1.9 * ray.Coverage : 1.68;
            rim += (Math.Abs(ray.X) + Math.Abs(ray.Y)) * k;
            dx += ray.X * k; dy += ray.Y * k;
            Curve(x, y, w, h, plate, ray.Interior, ref dx, ref dy);
        }

        private void Ridge(double u, double v, double rim, out double gx, out double gy)
        {
            gx = gy = 0;
            if (ridge <= 0) return;
            double strength = ridge * Math.Max(Sat(center / 62.0), Sat(rim * .8));
            if (strength <= 0) return;
            if (normals == null) EnsureNormals();
            int n = Sample(u, v, normals);
            gx = ((n >> 16 & 255) - 128) * strength * .057;
            gy = ((n & 255) - 128) * strength * .057;
        }

        internal void SceneRay(double x, double y, double w, double h, Rect plate,
            out double dx, out double dy, out double coverage, out double rim, out double detail)
        {
            Ray outer = Trace(x, y, w, h, false, 0, true);
            dx = dy = rim = detail = 0;
            coverage = outer.Coverage;
            if (coverage <= 0 || power == 0) return;
            Pass(ref outer, x, y, w, h, false, ref dx, ref dy, ref rim);
            if (!plate.IsEmpty && plate.Contains(x, y))
            {
                double px = x - plate.X, py = y - plate.Y;
                Ray inner = Trace(px, py, plate.Width, plate.Height, true, 1, true);
                Pass(ref inner, px, py, plate.Width, plate.Height, true, ref dx, ref dy, ref rim);
            }
            double gx, gy;
            Ridge(x + dx, y + dy, rim, out gx, out gy);
            detail = Math.Abs(gx) + Math.Abs(gy);
            dx += gx; dy += gy;
        }

        private static int Gleam(int pixel, double pos, double contribution)
        {
            // Narrow reflections of broad area lights, alternating along the two rims.
            double intensity = .40 * Pulse((pos - .12) * 4.5) + .23 * Pulse((pos - .73) * 5.8)
                + .35 * Pulse((pos - .86) * 19);
            if (intensity < .004) return pixel;
            return (int)Blend((uint)pixel, 0xffffffff, (uint)(intensity * contribution * 256));
        }

        // Analytic surface normals of a rounded lens. Light comes from the upper
        // left with a weaker return from the lower edge. The bevel's colour pair
        // separates with increasing dispersion, independently of the tint.
        private Ray Trace(double x, double y, double w, double h, bool plate, double alpha, bool opticsOnly = false)
        {
            double inset = plate ? .38 : 1.25;
            double radius = Math.Min(h * (plate ? .46 : .37), w * .45);
            double sx = x - .5 * w, sy = y - .5 * h;
            double qx = Math.Abs(sx) - .5 * w + radius + inset;
            double qy = Math.Abs(sy) - .5 * h + radius + inset;
            double nx = 0, ny = 0, depth;
            if (qx > 0 && qy > 0)
            {
                double len = Math.Sqrt(qx * qx + qy * qy);
                depth = radius - len;
                nx = (sx < 0 ? -qx : qx) / len;
                ny = (sy < 0 ? -qy : qy) / len;
            }
            else if (qx > qy) { depth = radius - qx; nx = sx < 0 ? -1 : 1; }
            else { depth = radius - qy; ny = sy < 0 ? -1 : 1; }
            double coverage = Sat(.5 + depth);
            double edgeSize = 1.4 + h * .27 * band;
            double z = Math.Max(0, depth);
            double t = Sat(1 - z / edgeSize);
            double bend = power * (1 - Math.Sqrt(1 - t * t));
            double displacement = Math.Min(h * .49, 19) * bend;
            double s = Sat(z / (.29 * h));
            double interior = body * s * s * (3 - 2 * s);
            if (opticsOnly) return new Ray { X = -nx * displacement, Y = -ny * displacement, Coverage = coverage, Interior = interior };
            double facing = -nx * .5145 - ny * .8575;
            double key = Math.Max(0, facing), back = Math.Max(0, -facing);
            double specular = Pulse((z - .52) / 1.04);
            double sheen = Sat(1 - z / (edgeSize * 1.6));
            double upper = 1 - y / h;
            double rim = light * (specular * (.16 + .79 * key + .45 * back) +
                .17 * key * sheen * sheen + .044 * upper * upper);
            double caustic = Pulse((z - (.9 + edgeSize * (.19 + .25 * power))) / (1.1 + edgeSize * .16));
            double shade = power * (.16 * Pulse((z - 1.8) / 1.5) +
                .115 * Pulse((z - .62 * edgeSize) / (.61 * edgeSize)) * (.35 + .65 * key));
            rim += caustic * power * (.035 + .138 * back);
            double bandWidth = 1 + edgeSize * .1;
            double warm = spectrum * power * Pulse((z - 1.28) / bandWidth) * .34;
            double cool = spectrum * power * Pulse((z - 1.28 - spectrum * 2.7) / bandWidth) * .31;
            if (facing < 0) { double exchange = warm; warm = cool; cool = exchange; }
            // Over-composite the directional highlights over the ink and contact shadow.
            double ink = plate ? alpha * (.95 + .05 * y / h) : 0;
            double dark = shade + ink * (1 - shade);
            double a = dark + (1 - dark) * Sat(rim + warm + cool);
            double gloss = Sat(rim);
            double r = dark * .048 + gloss + warm + cool * .13;
            double g = dark * .080 + gloss + warm * .57 + cool * .83;
            double b = dark * .122 + gloss + warm * .41 + cool;
            double outside = (1 - coverage) * (.18 + .16 * back) * Sat(1 + depth / 2.1);
            // Roll off before the icon and clock area even with a very wide bevel.
            double weight = plate ? Sat(alpha * 5) : 1 - .84 * Sat((z / h - .14) * 12.5);
            int opacity = (int)(255 * weight * Sat(a * coverage + outside) + .5);
            double gain = 255 * weight * coverage;
            int color = (opacity << 24) | ((int)(gain * Math.Min(a, r) + .5) << 16) |
                        ((int)(gain * Math.Min(a, g) + .5) << 8) | (int)(gain * Math.Min(a, b) + .5);
            return new Ray { X = -nx * displacement, Y = -ny * displacement, Coverage = coverage, Glow = color, Interior = interior };
        }

        private static BitmapSource Bitmap(int[] output, int width, int height)
        {
            var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, output, 4 * width);
            result.Freeze();
            return result;
        }

        // On the long straight edges the optical profile is constant per scanline.
        // Only the two end caps require per-pixel normals.
        internal void Prepare(double width, double height, double scale, Rect pill, bool drawMap)
        {
            scale = Math.Min(2.0, Math.Max(1, scale));
            var size = new Size(width, height);
            if (size == shellSize && shellScale == scale && lens == pill && shell != null &&
                (!drawMap || contours != null)) return;
            if (drawMap) EnsureTile();
            int w = Math.Max(1, (int)Math.Round(width * scale)), h = Math.Max(1, (int)Math.Round(height * scale));
            int[] pixels = new int[w * h], etch = drawMap ? new int[w * h] : null;
            bool inner = !pill.IsEmpty && pill.Width > 0 && pill.Height > 0;
            for (int iy = 0; iy < h; iy++)
            {
                double y = (iy + .5) * height / h;
                Ray center = Trace(width / 2, y, width, height, false, 0);
                bool cross = inner && y >= pill.Top && y < pill.Bottom;
                Ray inside = cross ? Trace(pill.Width / 2, y - pill.Top, pill.Width, pill.Height, true, 1) : new Ray();
                double shine = light * Pulse((Math.Min(y, height - y) - 2.4) / 1.9);
                for (int ix = 0; ix < w; ix++)
                {
                    int p = iy * w + ix;
                    double x = (ix + .5) * width / w;
                    Ray ray = x < height || width - x < height ? Trace(x, y, width, height, false, 0) : center;
                    pixels[p] = shine > 0 && ray.Coverage > .98 ? Gleam(ray.Glow, y < height / 2 ? x / width : 1 - x / width, shine) : ray.Glow;
                    if (!drawMap) continue;
                    double dx = 0, dy = 0, rim = 0;
                    Pass(ref ray, x, y, width, height, false, ref dx, ref dy, ref rim);
                    if (cross && x >= pill.Left && x < pill.Right)
                    {
                        Ray q = x - pill.Left < pill.Height || pill.Right - x < pill.Height
                            ? Trace(x - pill.Left, y - pill.Top, pill.Width, pill.Height, true, 1) : inside;
                        Pass(ref q, x - pill.Left, y - pill.Top, pill.Width, pill.Height, true, ref dx, ref dy, ref rim);
                        ray.Coverage *= 1 - .36 * q.Coverage;
                    }
                    int ink = Refract(x, y, dx, dy, Spread(rim), ray.Coverage);
                    if (ridge > 0 && ray.Coverage > 0)
                    {
                        double gx, gy;
                        Ridge(x + dx, y + dy, rim, out gx, out gy);
                        double facing = .51 * gx + .86 * gy;
                        double weight = (facing > 0 ? light * 32 : 16) * ray.Coverage;
                        uint opacity = (uint)Math.Min(99, Math.Abs(facing) * weight);
                        if (opacity > 0) ink = (int)Blend((uint)ink, facing > 0 ? 0xfff5feff : 0xff12212d, opacity);
                    }
                    etch[p] = ink;
                }
            }
            shell = Bitmap(pixels, w, h);
            contours = drawMap ? Bitmap(etch, w, h) : null;
            shellSize = size; shellScale = scale; lens = pill;
        }

        internal void Map(DrawingContext dc, Rect rect) { if (contours != null) dc.DrawImage(contours, rect); }
        internal void Rim(DrawingContext dc, Rect rect) { dc.DrawImage(shell, rect); }

        internal void Plate(DrawingContext dc, double width, double height, double dpi, int alpha)
        {
            if (alpha <= 0) return;
            var size = new Size(width, height);
            // Render the small capsule at double density for fractional DPI and the scaled preview.
            double scale = Math.Max(2, Math.Min(3, dpi));
            if (stripSize != size || stripAlpha != alpha || stripScale != scale || strip == null)
            {
                int w = (int)Math.Ceiling(width * scale), h = (int)Math.Ceiling(height * scale);
                var result = new int[w * h];
                for (int iy = 0; iy < h; iy++)
                {
                    double y = (iy + .5) * height / h;
                    int middle = Trace(width / 2, y, width, height, true, alpha / 100d).Glow;
                    double shine = light * Sat(alpha * .05) * Pulse((Math.Min(y, height - y) - 1.28) / 1.6);
                    for (int ix = 0; ix < w; ix++)
                    {
                        double x = (ix + .5) * width / w;
                        int color = x < height || width - x < height ?
                            Trace(x, y, width, height, true, alpha / 100d).Glow : middle;
                        color = shine > 0 && x > height / 2 && width - x > height / 2
                            ? Gleam(color, y < height / 2 ? x / width : 1 - x / width, shine) : color;
                        // A broad reflection follows the tilted capsule in both
                        // the preview and the live strip. Keep the text on top.
                        if (body > 0 && light > 0 && x > height * .5 && width - x > height * .5)
                        {
                            double u = (x - height * .5) / (width - height), v = y / height;
                            double slope = u + .18 * v;
                            double wide = Pulse((slope - .31) * 3.6) + .52 * Pulse((slope - .82) * 5.3);
                            double amount = body * light * Sat(alpha * .05) * wide * Pulse((v - .43) * 2.3);
                            if (amount > .015) color = (int)Blend((uint)color, 0xffedf7fc, (uint)(amount * 46));
                        }
                        result[iy * w + ix] = color;
                    }
                }
                strip = Bitmap(result, w, h);
                stripSize = size; stripAlpha = alpha; stripScale = scale;
            }
            dc.DrawImage(strip, new Rect(0, 0, width, height));
        }

        internal Brush Preview(int strength)
        {
            if (example != null && exampleStrength == strength) return example;
            var area = new Rect(0, 0, 756, 54);
            Prepare(area.Width, area.Height, 1.5, Rect.Empty, strength > 0);
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                if (strength > 0)
                {
                    dc.PushOpacity(Sat(strength * .01));
                    Map(dc, area);
                    dc.Pop();
                }
                Rim(dc, area);
            }
            var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
            brush.Freeze();
            example = brush; exampleStrength = strength;
            return example;
        }
    }
}
