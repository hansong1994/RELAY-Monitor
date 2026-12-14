using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    // A single retained image underneath the cached contours, lens rims and text.
    // Geometry, shell button masks, RGB offsets and blur footprints are compiled
    // only when the strip moves or a setting changes. A frame does no layout work.
    internal sealed class LiveBar : IDisposable
    {
        private readonly DrawingVisual visual;
        private SceneFeed feed;
        private BitmapSource last;
        private WriteableBitmap image;
        private LiquidBar optics;
        private List<Taskbar.Space> spaces;
        private Rect plate;
        private int width, height, blur, length;
        private double dpi, surfaceScale;
        private bool disposed, open, shown;
        private int[] source, output;
        private Sum[] sums;
        private Sample[] samples;
        internal bool Ready { get { return shown && !disposed; } }
        internal bool Failed { get; private set; }

        private struct Sum { internal int R, G, B; }
        private struct Tap { internal int I; internal byte X, Y; }
        private struct Sample
        {
            internal int At;
            internal Tap R, G, B;
            internal int TL, TR, Down;
            internal float Inv;
            internal byte Soft, A;
        }

        internal LiveBar(DrawingVisual layer) { visual = layer; }

        internal void Open(IntPtr hwnd)
        {
            if (disposed || open) return;
            open = true;
            try { feed = new SceneFeed(hwnd, Frame); }
            catch (Exception) { Clear(true); }
        }

        private bool SameSpaces(List<Taskbar.Space> gaps)
        {
            if (spaces == gaps) return true;
            if (spaces == null || gaps == null || spaces.Count != gaps.Count) return false;
            for (int i = 0; i < gaps.Count; i++)
                if (gaps[i].Left != spaces[i].Left || gaps[i].Right != spaces[i].Right) return false;
            return true;
        }

        internal void Configure(int w, int h, double scale, double targetDpi, LiquidBar lens, Rect capsule,
                                List<Taskbar.Space> gaps, int radius)
        {
            if (disposed) return;
            bool resize = w != width || h != height || targetDpi != surfaceScale;
            if (!resize && lens == optics && plate.Equals(capsule) && scale == dpi && radius == blur && SameSpaces(gaps)) return;
            if (resize)
            {
                Clear(false);
                width = w; height = h; surfaceScale = targetDpi;
                if (w < 2 || h < 2 || (long)w * h > int.MaxValue / 255)
                {
                    source = output = null; samples = null; sums = null;
                    Failed = true; return;
                }
                source = new int[w * h]; output = new int[w * h];
                samples = new Sample[w * h];
                sums = null;
            }
            optics = lens; plate = capsule; dpi = scale; spaces = gaps; blur = radius;
            if (samples == null) return;
            if (blur > 0 && sums == null) sums = new Sum[(w + 1) * (h + 1)];
            if (blur == 0) sums = null;
            Build();
            if (last != null) Frame(last);
        }

        private static double Sat(double d) { return d > 1 ? 1 : d < 0 ? 0 : d; }

        private Tap Pick(double x, double y, int l, int r)
        {
            x = Math.Max(l, Math.Min(r - .0001, x));
            y = Math.Max(0, Math.Min(height - 1.0001, y));
            int ix = (int)x, iy = (int)y;
            return new Tap { I = iy * width + ix, X = (byte)((x - ix) * 256), Y = (byte)((y - iy) * 256) };
        }

        // Ease the longest RGB ray toward the edge of its own empty interval
        // instead of stretching a single source column near a system button.
        private static double Limit(double dx, double room, double spread)
        {
            if (room <= 0) return 0;
            double limit = room / (1 + spread), t = Math.Abs(dx) / limit;
            if (t <= 2.0 / 3) return dx;
            return (dx < 0 ? -limit : limit) * (1 - 1 / (9 * t - 3));
        }

        private void Build()
        {
            length = 0;
            Array.Clear(output, 0, output.Length);
            double w = width / dpi, h = height / dpi;
            double clear = 1 - optics.Core * .64 * (1 - Sat(blur / 66.0));
            int stride = width + 1;
            // Gaps are already inset 8 DIP by UI Automation. Recover only 5 DIP
            // for a feathered boundary without ever sampling a neighbouring icon.
            var left = new int[width];
            var right = new int[width];
            if (spaces != null) foreach (var gap in spaces)
            {
                int a = Math.Max(0, (int)Math.Ceiling((gap.Left - 5) * dpi));
                int b = Math.Min(width - 1, (int)Math.Floor((gap.Right + 5) * dpi));
                for (int x = a; x <= b; x++) { left[x] = a; right[x] = b; }
            }
            for (int y = 0; y < height; y++)
            {
                double edge = Math.Min(y + .5, height - .5 - y);
                double guard = Sat((height * .108 - edge) / Math.Max(1, height * .062));
                for (int x = 0; x < width; x++)
                {
                    bool free = right[x] > left[x];
                    if (!free && guard <= 0) continue;
                    int l = free ? left[x] : 0, r = free ? right[x] : width - 1;
                    double dx, dy, cover, rim, detail;
                    optics.SceneRay((x + .5) / dpi, (y + .5) / dpi, w, h, plate,
                                    out dx, out dy, out cover, out rim, out detail);
                    if (cover <= 0) continue;
                    double spread = optics.Spread(rim);
                    dx *= dpi; dy *= dpi;
                    if (!free)
                    {
                        // Only the outer few rows are safe at shell buttons, the
                        // clock and while Explorer's layout is still unknown.
                        cover *= guard * .68;
                        dx = 0;
                        double safe = Math.Max(0, Math.Floor(height * .108) - edge - .5) / (1 + spread);
                        dy = Math.Max(-safe, Math.Min(safe, dy));
                    }
                    else
                    {
                        dx = Limit(dx, dx < 0 ? x - l : r - x, spread);
                        cover *= Sat(Math.Min(x - l, r - x) / (5 * dpi));
                    }
                    if (cover < .005) continue;
                    double distance = (Math.Abs(dx) + Math.Abs(dy)) / dpi;
                    // Leave the optical edge sharp and soften the quiet centre
                    // with one summed-area lookup per pixel. No blur crosses into
                    // a shell button, and increasing the radius has constant cost.
                    double blend = free && blur > 0 ? Sat(1 - rim / 2.45) * clear * (1 - .69 * Sat(detail)) : 0;
                    int radius = (int)Math.Round(blur * .42 * dpi * (.24 + .76 * blend));
                    if (radius < 1) blend = 0;
                    if (distance < .017 && blend == 0) continue;
                    Sample p = new Sample { At = y * width + x, A = (byte)(255 * cover + .5),
                        Soft = (byte)(255 * blend + .5) };
                    if (p.Soft < 255)
                    {
                        p.G = Pick(x + dx, y + dy, l, r);
                        if (spread > 0)
                        {
                            p.R = Pick(x + dx * (1 + spread), y + dy * (1 + spread), l, r);
                            p.B = Pick(x + dx * (1 - spread), y + dy * (1 - spread), l, r);
                        }
                        else p.R = p.B = p.G;
                    }
                    if (p.Soft > 0)
                    {
                        int cx = Math.Max(l, Math.Min(r, (int)Math.Round(x + dx)));
                        int cy = Math.Max(0, Math.Min(height - 1, (int)Math.Round(y + dy)));
                        int x0 = Math.Max(l, cx - radius), x1 = Math.Min(r, cx + radius) + 1;
                        int y0 = Math.Max(0, cy - radius), y1 = Math.Min(height - 1, cy + radius) + 1;
                        p.TL = y0 * stride + x0;
                        p.TR = y0 * stride + x1;
                        p.Down = (y1 - y0) * stride;
                        p.Inv = 1f / ((x1 - x0) * (y1 - y0));
                    }
                    samples[length++] = p;
                }
            }
        }

        private void Integrate()
        {
            int stride = width + 1, src = 0;
            for (int y = 1; y <= height; y++)
            {
                int r = 0, g = 0, b = 0;
                int start = y * stride;
                for (int x = 1; x <= width; x++)
                {
                    int pixel = source[src++];
                    r += pixel >> 16 & 255; g += pixel >> 8 & 255; b += pixel & 255;
                    int i = start + x;
                    sums[i].R = sums[i - stride].R + r;
                    sums[i].G = sums[i - stride].G + g;
                    sums[i].B = sums[i - stride].B + b;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Channel(Tap t, int shift)
        {
            int p = t.I, j = p + width;
            int a = (source[p] >> shift & 255) * (256 - t.X) + (source[p + 1] >> shift & 255) * t.X;
            int b = (source[j] >> shift & 255) * (256 - t.X) + (source[j + 1] >> shift & 255) * t.X;
            return (a * (256 - t.Y) + b * t.Y + 32768) >> 16;
        }

        private void Resolve(ref Sample p)
        {
            int r = 0, g = 0, b = 0;
            if (p.Soft > 0)
            {
                Sum tl = sums[p.TL], tr = sums[p.TR], bl = sums[p.TL + p.Down], br = sums[p.TR + p.Down];
                r = (int)((br.R - bl.R - tr.R + tl.R) * p.Inv + .5f);
                g = (int)((br.G - bl.G - tr.G + tl.G) * p.Inv + .5f);
                b = (int)((br.B - bl.B - tr.B + tl.B) * p.Inv + .5f);
            }
            if (p.Soft < 255)
            {
                int rr = Channel(p.R, 16), gg = Channel(p.G, 8), bb = Channel(p.B, 0);
                if (p.Soft == 0) { r = rr; g = gg; b = bb; }
                else
                {
                    int s = p.Soft, t = 255 - s;
                    r = (r * s + rr * t + 127) / 255;
                    g = (g * s + gg * t + 127) / 255;
                    b = (b * s + bb * t + 127) / 255;
                }
            }
            int a = p.A;
            output[p.At] = a == 255 ? (-1 << 24) | (r << 16) | (g << 8) | b :
                (a << 24) | ((r * a + 127) / 255 << 16) | ((g * a + 127) / 255 << 8) | ((b * a + 127) / 255);
        }

        private void Frame(BitmapSource frame)
        {
            if (disposed) return;
            if (frame == null || source == null || frame.PixelWidth != width || frame.PixelHeight != height ||
                (frame.Format != PixelFormats.Pbgra32 && frame.Format != PixelFormats.Bgra32))
            {
                Clear(true);
                return;
            }
            try
            {
                last = frame;
                frame.CopyPixels(source, width * 4, 0);
                if (sums != null) Integrate();
                for (int i = 0; i < length; i++) Resolve(ref samples[i]);
                if (image == null) image = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
                image.WritePixels(new Int32Rect(0, 0, width, height), output, width * 4, 0);
                if (!shown)
                {
                    using (var dc = visual.RenderOpen())
                        dc.DrawImage(image, new Rect(0, 0, width / surfaceScale, height / surfaceScale));
                    shown = true;
                }
                Failed = false;
            }
            catch (Exception) { Clear(true); }
        }

        private void Clear(bool failed)
        {
            last = null;
            if (shown) using (visual.RenderOpen()) { }
            image = null;
            if (source != null) Array.Clear(source, 0, source.Length);
            if (output != null) Array.Clear(output, 0, output.Length);
            if (sums != null) Array.Clear(sums, 0, sums.Length);
            Failed = failed; shown = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { if (feed != null) feed.Dispose(); }
            catch (Exception) { }
            Clear(false);
            feed = null; samples = null; sums = null; source = output = null;
        }
    }
}
