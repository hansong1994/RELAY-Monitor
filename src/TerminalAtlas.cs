using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    // Draw once on an STA thread. All render resources except the frozen atlas
    // are local, so the result can be shared with any of the UI dispatchers.
    internal static class TerminalAtlas
    {
        const int Size = 900, Stride = Size / 2 + 2;

        internal static BitmapSource Create()
        {
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.DrawImage(Relief(), new Rect(0, 0, Size, Size));
                DrawDistrict(dc);
                DrawNetwork(dc);
            }
            var target = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
            target.Render(drawing);
            target.Freeze();
            return target;
        }

        // Smooth noise with a fixed seed gives repeatable topography at every launch.
        static double Noise(double[] grid, double x, double y)
        {
            int i = (int)x, j = (int)y;
            double u = x - i, v = y - j;
            u = u * u * (3 - 2 * u);
            v = v * v * (3 - 2 * v);
            int p = (i & 127) + 128 * (j & 127);
            int q = ((i + 1) & 127) + 128 * (j & 127);
            double a = grid[p] + u * (grid[q] - grid[p]);
            p = (p + 128) & 16383;
            q = (q + 128) & 16383;
            return a + v * (grid[p] + u * (grid[q] - grid[p]) - a);
        }

        static BitmapSource Relief()
        {
            var random = new Random(18657);
            var grid = new double[128 * 128];
            for (int i = 0; i < grid.Length; i++) grid[i] = random.NextDouble() * 2 - 1;

            // Warp the main ridge direction, then add successively smaller spurs.
            // The final high-frequency layer affects lighting only, keeping the
            // contour lines smooth even on exposed rock faces.
            var field = new double[Stride * Stride];
            var rock = new double[field.Length];
            for (int j = 0, k = 0; j < Stride; j++)
            for (int i = 0; i < Stride; i++, k++)
            {
                double x = 2 * i, y = 2 * j;
                double u = x + 58 * Noise(grid, 12 + x / 140, 38 + y / 132)
                             + 12 * Noise(grid, 37 + x / 56, 29 + y / 51);
                double v = y + 56 * Noise(grid, 42 + x / 162, 22 + y / 168)
                             + 11 * Noise(grid, 62 + x / 49, 56 + y / 51);
                double a = .78 * u + .63 * v, b = .78 * v - .63 * u;
                double ridge = Noise(grid, 25 + a / 169, 31 + b / 265);
                double baseHeight = 68 * (1 - Math.Abs(ridge))
                    + 53 * Noise(grid, 32 + u / 308, 63 + v / 237)
                    + 23 * Noise(grid, 19 + b / 88, 56 + a / 115)
                    + 8.6 * Noise(grid, 39 + v / 53, 96 + u / 50)
                    + 2.9 * Noise(grid, 49 + a / 23, 57 + b / 34);
                field[k] = baseHeight + 256;
                rock[k] = baseHeight + 1.7 * Noise(grid, 91 + u / 13, 54 + v / 14)
                                     + .8 * Noise(grid, 177 + a / 6, 177 + b / 8);
            }

            var pixels = new byte[Size * Size * 4];
            uint grain = 574217;
            for (int y = 0, p = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = (y >> 1) * Stride + (x >> 1), j = i + Stride;
                double u = .25 + .5 * (x & 1), v = .25 + .5 * (y & 1);
                double dx = field[i + 1] - field[i], dy = field[j] - field[i];
                double cross = field[j + 1] - field[j] - dx;
                double h = field[i] + dx * u + dy * v + cross * u * v;
                dx += cross * v;
                dy += cross * u;
                double slope = .5 * Math.Sqrt(dx * dx + dy * dy);
                double sx = rock[i + 1] - rock[i], sy = rock[j] - rock[i];
                double d = rock[j + 1] - rock[j] - sx;
                sx += d * v;
                sy += d * u;
                double light = (sx * .77 + sy * .64 + 1.4) / Math.Sqrt(3.1 + sx * sx + sy * sy);

                // Use height divided by its local gradient for width in screen pixels.
                int level = (int)(h / 8 + .5);
                double dist = Math.Abs(h - level * 8) / (.08 + slope);
                bool major = (level & 3) == 0;
                double line = Math.Min(1, Math.Max(0, (major ? 1.48 : 1.14) - dist));
                double relief = 17 + (h - 240) * .123 + light * 26
                    + line * (major ? 30 : 17) - Math.Max(0, 1 - Math.Abs(dist - 1.46)) * 4;
                grain = unchecked(1664525u * grain + 1013904223u);
                double radius = ((x - 450) * (x - 450) + (y - 450) * (y - 450)) / 202500.0;
                double tone = 11 + relief * (1 - Math.Min(.56, .42 * radius * radius))
                    + Math.Max(0, 1 - radius * 1.6) * (light * 58 + line * 19)
                    + ((int)(grain >> 28) - 7) * .42;
                int t = (int)Math.Max(10, tone);
                pixels[p++] = (byte)(t + 2);
                pixels[p++] = (byte)(t + 1);
                pixels[p++] = (byte)(t - 1);
                pixels[p++] = 255;
            }
            return BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, pixels, Size * 4);
        }

        static Color Tint(uint argb)
        {
            return Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        }

        static SolidColorBrush Paint(uint argb) { return new SolidColorBrush(Tint(argb)); }
        static Pen Stroke(uint argb, double width)
        {
            return new Pen(Paint(argb), width) { LineJoin = PenLineJoin.Round };
        }

        static void DrawDistrict(DrawingContext dc)
        {
            // A survey boundary stepping around the ridge, quays and rail yards.
            var area = Geometry.Parse(
                "M170,437 L184,418 183,402 199,386 226,382 241,363 267,362 286,333 275,321 " +
                "259,325 245,309 247,291 265,284 273,266 298,249 326,263 342,246 360,251 " +
                "375,231 409,235 416,206 440,191 442,169 471,163 491,179 512,176 533,190 " +
                "528,227 498,245 519,261 554,256 580,245 605,263 612,282 606,302 629,324 " +
                "655,315 680,328 695,323 719,345 710,373 726,389 713,409 687,414 677,439 " +
                "644,447 627,466 594,462 584,474 601,500 638,504 655,521 652,551 634,562 " +
                "633,577 611,596 585,590 552,567 541,580 549,609 531,628 501,624 479,639 " +
                "458,630 453,612 433,604 437,579 409,555 388,571 365,570 357,604 332,612 " +
                "309,609 304,575 286,564 265,569 234,539 241,513 231,492 211,491 197,470 " +
                "180,466 Z");
            dc.PushTransform(new TranslateTransform(4, 12));
            dc.DrawGeometry(null, Stroke(0x8b0c0b08, 8), area);
            dc.Pop();
            for (int z = 9; z > 0; z--)
            {
                dc.PushTransform(new TranslateTransform(z * .28, z));
                dc.DrawGeometry(null, Stroke(z == 9 ? 0xe8d4a317 : 0xca79550c, 2), area);
                dc.Pop();
            }
            var fill = new LinearGradientBrush { StartPoint = new Point(.14, 0), EndPoint = new Point(.75, 1) };
            fill.GradientStops.Add(new GradientStop(Tint(0x85e7b316), 0));
            fill.GradientStops.Add(new GradientStop(Tint(0x93ffdd34), .36));
            fill.GradientStops.Add(new GradientStop(Tint(0x75c49c11), .7));
            fill.GradientStops.Add(new GradientStop(Tint(0x99ffdd37), 1));
            dc.DrawGeometry(fill, Stroke(0x9affdd27, 1.5), area);
            dc.PushClip(area);
            var stripe = Stroke(0x59ffeb6b, 2.15);
            for (int i = 150; i < 1300; i += 9)
                dc.DrawLine(stripe, new Point(i, 140), new Point(i - 530, 670));
            dc.Pop();
            dc.DrawGeometry(null, Stroke(0x8bc77e08, 6), area);
            dc.DrawGeometry(null, Stroke(0xffffe049, 2.35), area);
        }

        static void DrawNetwork(DrawingContext dc)
        {
            var arterial = Geometry.Parse(
                "M-5,664 L119,580 128,546 189,499 246,471 292,464 341,411 386,407 " +
                "434,372 512,372 551,397 604,393 641,358 703,367 759,347 786,316 917,261 " +
                "M444,-5 L423,95 445,141 418,184 420,256 449,293 453,352 434,372 " +
                "M341,411 L347,472 377,501 441,488 479,457 527,470 544,502 532,554 563,588 " +
                "563,627 548,652 550,690 594,727 585,765 672,912");
            dc.DrawGeometry(null, Stroke(0xa626241e, 7), arterial);
            dc.DrawGeometry(null, Stroke(0x7cf2ebce, 3.3), arterial);
            dc.DrawGeometry(null, Stroke(0x8829271b, 1.2), arterial);
            var roads = Geometry.Parse(
                "M194,495 L165,449 166,382 220,336 248,341 283,304 315,299 343,320 " +
                "381,302 393,265 420,256 475,248 531,285 584,296 604,331 604,393 " +
                "M284,304 L303,343 341,348 341,411 M343,320 L341,348 393,360 434,372 " +
                "M386,407 L394,430 427,454 441,488 M527,470 L553,447 551,397 " +
                "M604,393 L622,428 590,445 553,447 M512,372 L509,329 531,285 " +
                "M246,471 L278,508 303,510 347,472 M303,510 L341,561 386,554 377,501 " +
                "M341,561 L310,596 304,656 253,710 247,740 38,909 " +
                "M532,554 L492,564 468,553 428,569 404,610 393,670 435,706 446,912 " +
                "M544,502 L587,522 602,543 667,526 709,551 758,544 908,607");
            dc.DrawGeometry(null, Stroke(0x88232115, 4), roads);
            dc.DrawGeometry(null, Stroke(0x68dfd7bd, 1.6), roads);
            var works = Geometry.Parse(
                "M0,0h24v13h-24z M3,17h10v9h-10z M17,17h7v9h-7z " +
                "M29,0h9v26h-9z M43,4h12v8h-12z M43,16h12v8h-12z");
            var shed = Geometry.Parse("M0,0h28v7h-28z M0,10h28v6h-28z M32,1h9v15h-9z");
            Factory(dc, works, 280, 381, -4, .95);
            Factory(dc, shed, 293, 277, 16, .69);
            Factory(dc, works, 431, 220, -9, .93);
            Factory(dc, shed, 461, 314, -4, .83);
            Factory(dc, shed, 550, 364, -4, 1.07);
            Factory(dc, works, 568, 409, -5, .69);
            Factory(dc, works, 486, 498, 15, .89);
            Factory(dc, shed, 478, 582, -12, .83);
            Factory(dc, shed, 300, 488, -41, 1.05);
            Factory(dc, works, 325, 518, -30, .7);
            Factory(dc, shed, 185, 386, -39, .65);
            Factory(dc, shed, 697, 523, 26, .72);
            Factory(dc, shed, 350, 651, 6, .8);
        }

        static void Factory(DrawingContext dc, Geometry shape, double x, double y, double angle, double scale)
        {
            Matrix matrix = Matrix.Identity;
            matrix.Scale(scale, scale);
            matrix.Rotate(angle);
            matrix.Translate(x, y);
            dc.PushTransform(new MatrixTransform(matrix));
            dc.PushTransform(new TranslateTransform(1, 4));
            dc.DrawGeometry(Paint(0x8919150a), null, shape);
            dc.Pop();
            dc.DrawGeometry(Paint(0x9b4b4532), Stroke(0xbfe7d990, 1.6), shape);
            var tank = Paint(0xbcfdedbb);
            dc.DrawEllipse(tank, null, new Point(-6, 3), 2.4, 2.4);
            dc.DrawEllipse(tank, null, new Point(-6, 10), 2.4, 2.4);
            dc.Pop();
        }
    }
}
