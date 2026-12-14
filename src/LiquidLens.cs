using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace Relay
{
    // Sample a live local crop for MINI, the artwork for interactive previews,
    // or the wallpaper for the desktop-only mode and native fallback.
    internal sealed class LiquidLens : FrameworkElement
    {
        private bool enabled, active, watching;
        private double bend, band, spread, shine, frost, clear, corner, center, relief, ink;
        internal bool SurveyActive {get{return shader!=null&&enabled&&bend>0&&center>0&&relief>0&&ink>0;}}
        private FrameworkElement poster;
        private BitmapSource live;
        internal bool Supported {get{return shader!=null;}}
        internal void Live(BitmapSource value)
        {
            if(live==value)return;
            live=value;
            if(shader!=null)shader.Input(value);
            textureDirty=true;Watch();InvalidateVisual();
        }
        private HwndSource host;
        private readonly HwndSourceHook hook;
        private LensEffect shader;
        private bool textureDirty;
        private Size textureSize;
        private Point light;
        private Rect previous = Rect.Empty;

        readonly bool strip;
        internal LiquidLens(bool narrowBand=false)
        {
            strip=narrowBand;
            IsHitTestVisible = false;
            Focusable = false;
            hook = Message;
            Loaded += delegate { Sync(); };
            Unloaded += delegate { Stop(); };
            IsVisibleChanged += delegate { Sync(); };
        }

        internal void Set(bool enabled, int refraction, int edge, int dispersion, int highlight,
                          int blur, int transparency, double radius, int centerPower=62,int reliefPower=72,int mapDensity=52)
        {
            this.enabled = enabled;
            bend = Unit(refraction);
            center=Unit(centerPower);relief=Unit(reliefPower);ink=Unit(mapDensity);
            band = Unit(edge);
            spread = Unit(dispersion);
            shine = Unit(highlight);
            frost = Unit(blur);
            clear = Unit(transparency);
            corner = double.IsNaN(radius) ? 0 : Math.Max(0, radius);
            Sync();
        }

        // The poster must not contain the lens. A VisualBrush tracks live artwork
        // transitions without rasterizing the preview on the UI thread.
        internal void Preview(FrameworkElement poster)
        {
            if (this.poster == poster) return;
            Stop();
            this.poster = poster;
            Sync();
        }

        private static double Unit(int value) { return Math.Max(0, Math.Min(100, value)) * .01; }

        private void Sync()
        {
            if (!enabled || !IsLoaded || !IsVisible || (bend <= 0 && shine <= 0))
            {
                Stop();
                return;
            }
            if (!active)
            {
                active = true;
                host = PresentationSource.FromVisual(this) as HwndSource;
                if (host != null) host.AddHook(hook);
                RenderCapability.TierChanged += TierChanged;
                if (poster != null) LayoutUpdated += Layout;
                RenewEffect();
            }
            Watch();
            InvalidateVisual();
        }

        private void Watch()
        {
            bool need = active && shader != null && poster == null && live == null && bend > 0;
            if (watching == need) return;
            watching = need;
            if (need) Desktop.Join(this);
            else Desktop.Leave(this);
        }

        private void Stop()
        {
            if (!active) return;
            active = false;
            Watch();
            LayoutUpdated -= Layout;
            RenderCapability.TierChanged -= TierChanged;
            if (host != null && !host.IsDisposed) host.RemoveHook(hook);
            host = null;
            Effect = null;
            shader = null;
            previous = Rect.Empty;
            InvalidateVisual();
        }

        private void TierChanged(object sender, EventArgs e)
        {
            if (!active) return;
            RenewEffect();
            Watch();
            InvalidateVisual();
        }

        private void RenewEffect()
        {
            textureDirty = true;
            shader = null;
            if (!SystemParameters.HighContrast && RenderCapability.IsPixelShaderVersionSupported(3, 0))
            {
                try { shader = new LensEffect(strip); if(live!=null)shader.Input(live); }
                catch (Exception) { } // No usable compiler or shader device. Keep vector highlights.
            }
            Effect = shader;
        }

        private IntPtr Message(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x001A && wp.ToInt64() == 0x43) // SPI_SETHIGHCONTRAST
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { TierChanged(null, EventArgs.Empty); }));
            if (watching)
            {
                if (msg == 0x007E || msg == 0x031A || (msg == 0x001A && wp.ToInt64() == 20))
                    Desktop.Refresh();
                if (msg == 0x0003 || msg == 0x02E0 || msg == 0x0232)
                    InvalidateVisual(); // WM_MOVE, WM_DPICHANGED, WM_EXITSIZEMOVE
            }
            return IntPtr.Zero;
        }

        private Rect SampleBounds()
        {
            Rect box = new Rect(RenderSize);
            if (poster != null)
            {
                if (!poster.IsLoaded || poster == this || poster.IsAncestorOf(this)) return Rect.Empty;
                return TransformToVisual(poster).TransformBounds(box);
            }
            if (!watching || host == null || host.IsDisposed || host.CompositionTarget == null) return Rect.Empty;
            if(strip)return new Rect(PointToScreen(new Point()),PointToScreen(new Point(box.Width,box.Height)));
            Matrix m = host.CompositionTarget.TransformToDevice;
            return new Rect(PointToScreen(new Point()), new Size(box.Width * m.M11, box.Height * m.M22));
        }

        private void Layout(object sender, EventArgs e)
        {
            // Account for an illustration or card moving within a stationary HWND.
            if (shader == null || bend <= 0 || RenderSize.Width < 2 || RenderSize.Height < 2 ||
                SystemParameters.HighContrast) return;
            try { if (previous != SampleBounds()) InvalidateVisual(); }
            catch (InvalidOperationException) { } // Visuals being detached.
        }

        protected override void OnRender(DrawingContext dc)
        {
            Size size = RenderSize;
            if (!active || size.Width < 2 || size.Height < 2 || SystemParameters.HighContrast) return;
            double small = Math.Min(size.Width, size.Height);
            double radius = Math.Min(corner, small * .5);
            double width = Math.Max(1, Math.Min(3 + 42 * band, small * .43));
            if (shader == null)
            {
                var edge = new LinearGradientBrush(Color.FromArgb((byte)(219 * shine), 255, 255, 255),
                    Color.FromArgb((byte)(44 * shine), 184, 215, 232), 66);
                edge.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(14 * shine), 255, 255, 255), .62));
                dc.DrawRoundedRectangle(null, new Pen(edge, 1), new Rect(.5, .5, size.Width - 1, size.Height - 1),
                    radius, radius);
                return;
            }
            Rect current = Rect.Empty;
            if (bend > 0)
            {
                try { current = SampleBounds(); }
                catch (InvalidOperationException) { }
            }
            Rect area = new Rect(size);
            // Slider changes usually need only three constants. Keep the brush,
            // texture geometry and image resources until the mapping changes.
            if (textureDirty || textureSize != size || previous != current)
            {
                textureDirty = false;
                textureSize = size;
                previous = current;
                light = new Point(-.55, -.84);
                using (DrawingContext texture = shader.Source.RenderOpen())
                {
                    texture.DrawRectangle(Brushes.Transparent, null, area);
                    if (previous.Width > 0 && previous.Height > 0)
                    {
                        if (poster == null) light = Desktop.Paint(texture, previous, area);
                        else texture.DrawRectangle(new VisualBrush(poster) {
                            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = previous, Stretch = Stretch.Fill,
                            AutoLayoutContent = false }, null, area);
                    }
                }
            }
            shader.Update(new Point4D(size.Width, size.Height, radius, width),
                new Point4D(bend, spread, shine, frost), new Point4D(light.X, light.Y, clear, live!=null?2:poster == null ? 0 : 1),center,relief,ink);
            // Software rendering can ignore a ps_3_0 effect. Keep its implicit
            // input transparent so the wallpaper can never replace the window.
            dc.DrawRectangle(Brushes.Transparent, null, area);
        }

        private sealed class LensEffect : ShaderEffect
        {
            internal readonly DrawingVisual Source = new DrawingVisual();
            private static readonly DependencyProperty Texture = RegisterPixelShaderSamplerProperty(
                "Texture", typeof(LensEffect), 0, SamplingMode.Bilinear);
            private static readonly DependencyProperty Diffuse = RegisterPixelShaderSamplerProperty(
                "Diffuse",typeof(LensEffect),1,SamplingMode.Bilinear);
            private static readonly DependencyProperty Elevation=RegisterPixelShaderSamplerProperty(
                "Elevation",typeof(LensEffect),2,SamplingMode.NearestNeighbor);
            private static readonly DependencyProperty GridUV=Register("GridUV",4);
            private static readonly DependencyProperty Field = Register("Field",3);
            private readonly DrawingVisual diffuseSource=new DrawingVisual();
            private readonly BlurEffect blur=new BlurEffect{RenderingBias=RenderingBias.Performance};
            private double diffuseWidth,diffuseHeight,diffuseRadius=-1;
            private static readonly DependencyProperty Shape = Register("Shape", 0);
            private static readonly DependencyProperty Glass = Register("Glass", 1);
            private static readonly DependencyProperty Light = Register("Light", 2);
            private static DependencyProperty Register(string name, int index)
            {
                return DependencyProperty.Register(name, typeof(Point4D), typeof(LensEffect),
                    new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(index)));
            }

            private static readonly DependencyProperty Band = Register("Band",5);
            public LensEffect(bool strip)
            {
                var pixel = new PixelShader { ShaderRenderMode = ShaderRenderMode.HardwareOnly };
                using (var input = new MemoryStream(Bytecode.Value, false)) pixel.SetStreamSource(input);
                pixel.Freeze();
                PixelShader = pixel;
                SetValue(Texture, new VisualBrush(Source) { Stretch = Stretch.Fill, AutoLayoutContent = false });
                UpdateShaderValue(Texture);
                diffuseSource.Effect=blur;
                SetValue(Diffuse,new VisualBrush(diffuseSource){Stretch=Stretch.Fill,AutoLayoutContent=false});
                UpdateShaderValue(Diffuse);
                SetValue(Elevation,strip?Contours.BandElevation:Contours.Elevation);
                // Align the same narrow survey strip with the vector linework.
                // TaskbarTexture starts at (103,49) in a 5-DIP grid, scaled by .7.
                SetValue(Band,strip?new Point4D(103d/5,49d/5,1,0):new Point4D());
                UpdateShaderValue(Band);
                SetValue(GridUV,Contours.TextureCoords);
                UpdateShaderValue(Elevation);
                UpdateShaderValue(GridUV);
                UpdateShaderValue(Field);
                UpdateShaderValue(Shape);
                UpdateShaderValue(Glass);
                UpdateShaderValue(Light);
            }

            internal void Input(BitmapSource value)
            {
                Brush brush=value!=null?(Brush)new ImageBrush(value){Stretch=Stretch.Fill}:
                    new VisualBrush(Source){Stretch=Stretch.Fill,AutoLayoutContent=false};
                SetValue(Texture,brush);diffuseRadius=-1;
            }
            internal void Update(Point4D shape, Point4D glass, Point4D light, double center,double relief,double ink)
            {
                // A low-pass copy and the sharp input share one distortion field.
                // Pad by mirroring the exact crop, never by reading outside it.
                double r=Math.Ceiling(glass.W*24);
                if(center>0&&glass.X>0&&r>0&&(diffuseRadius!=r||diffuseWidth!=shape.X||diffuseHeight!=shape.Y)){
                    diffuseRadius=r;diffuseWidth=shape.X;diffuseHeight=shape.Y;
                    blur.Radius=r;
                    var raw=GetValue(Texture) as ImageBrush;
                    TileBrush source=raw!=null?(TileBrush)new ImageBrush(raw.ImageSource):
                        new VisualBrush(Source){Stretch=Stretch.Fill,AutoLayoutContent=false};
                    source.ViewportUnits=BrushMappingMode.Absolute;
                    source.Viewport=new Rect(0,0,shape.X,shape.Y);
                    source.Stretch=Stretch.Fill;source.TileMode=TileMode.FlipXY;
                    using(var context=diffuseSource.RenderOpen())
                        context.DrawRectangle(source,null,new Rect(-r,-r,shape.X+2*r,shape.Y+2*r));
                    var image=new VisualBrush(diffuseSource){ViewboxUnits=BrushMappingMode.Absolute,
                        Viewbox=new Rect(0,0,shape.X,shape.Y),AutoLayoutContent=false,Stretch=Stretch.Fill};
                    SetValue(Diffuse,image);
                }
                SetValue(Field,new Point4D(center,relief,ink,Contours.Density*.01));
                SetValue(Shape, shape);
                SetValue(Glass, glass);
                SetValue(Light, light);
            }

            // Implementation for RELAY. The material model is inspired by the
            // rounded lens and chromatic sampling in Atrium Desktop's glass.hlsl.
            // Normalized texture coordinates, DIP geometry, premultiplied output.
            private const string Hlsl = @"
sampler2D scene : register(s0);
sampler2D diffuseScene : register(s1);
sampler2D heightGrid : register(s2);
float4 field : register(c3); // face strength, relief, line opacity
float4 gridUV : register(c4);
float4 band : register(c5);
float4 shape : register(c0); // extent, corner radius, band width
float4 glass : register(c1); // refraction, dispersion, highlight, frost
float4 light : register(c2); // key light, transparency, preview

float4 sampleAt(float2 uv)
{
    return tex2Dlod(scene, float4(saturate(uv), 0, 0));
}

float altitude(float2 grid) {
    float2 v=tex2Dlod(heightGrid,float4(grid,0,0)).rg;
    return dot(v,float2(32.0,32.0/255.0))-12.0;
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 extent = shape.xy * 0.5;
    float2 pos = (uv - 0.5) * shape.xy;
    float2 q = abs(pos) - extent + shape.z;
    float2 arc = max(q, 0.0);
    float arcLen = length(arc);
    float depth = shape.z - arcLen - min(0, max(q.x, q.y));
    float aa = clamp(fwidth(depth), 0.25, 1.5);
    float bulk = field.x * glass.x;
    if (bulk <= 0 && depth > shape.w) return 0;
    float2 flat = (q.x > q.y) ? float2(1,0) : float2(0,1);
    float2 normal = sign(pos) * (arcLen > 0.001 ? arc / max(arcLen, 0.001) : flat);
    float envelope = saturate(1 - depth / shape.w);
    float coverage = saturate(0.5 + depth / aa);
    float slope = envelope * envelope;
    float curvature = lerp(slope, 1 - sqrt(saturate(1 - slope)), 0.68);
    float pitch = min(min(extent.x, extent.y) * 0.84, 4 + 1.35 * shape.w);
    float2 inward = -normal / shape.xy;
    float travel = pitch * glass.x * curvature;
    // A thick off-axis aspheric lens bends even the axial ray. Its pupil
    // and sagittal terms span the complete face, independent of rim width.
    float2 plane = 2.0*uv-1.0;
    float2 pupil = (float2(.11,-.07)-plane)*(.215+.10*dot(plane,plane));
    float2 bow = float2(.076,-.063)*(1.0-2.0*plane.yx*plane.yx);
    float2 offset = (pupil+bow)*min(extent,310.0)*bulk*1.34;
    float2 center = uv + (offset / shape.xy) + inward * travel;
    // The same continuous elevation field generates the ink AND the
    // surface normals. Local slope redirects rays across the etched grooves.
    float2 contourUV = lerp(uv,center,.57*(1-band.z));
    // Decode the two bytes BEFORE interpolation. Fixed-point samplers
    // can otherwise leave stair steps even on a gently sloping ridge.
    float2 cell = gridUV.zw / 2.5;
    float2 coordinate = lerp(saturate(contourUV)*gridUV.xy/cell,uv*shape.xy/3.5+band.xy,band.z)+2.0;
    float2 part = frac(coordinate);
    float2 at = (floor(coordinate)+.5)*cell;
    float tl = altitude(at);
    float tr = altitude(at+float2(cell.x,0));
    float bl = altitude(at+float2(0,cell.y));
    float br = altitude(at+cell);
    float level = lerp(lerp(tl,tr,part.x),lerp(bl,br,part.x),part.y)*field.w;
    float2 grad = float2(ddx(level),ddy(level));
    float gradSize = max(.001,length(grad));
    float2 downhill = -grad/gradSize;
    float major = 1.0-step(.12,abs(frac((floor(level+.5)+.5)*.25)-.125));
    float crest = (frac(level+.5)-.5)/gradSize;
    float flank = abs(crest);
    float spacing = 1-smoothstep(.21,.48,gradSize);
    float density = field.z * smoothstep(0,.04,bulk) * smoothstep(0,.03,field.y);
    float relief = field.y * density * saturate(glass.x*1.5);
    float mountain = saturate(gradSize*13.5/max(.35,field.w))*relief;
    float bead = exp2(-crest*crest*(.45-.23*major));
    float push = mountain*(2.5+1.9*major*bead+3.7*bead*spacing);
    center += downhill*(push/shape.xy);
    float2 spectral = (inward * min(travel * 0.31, 5.5) + clamp(offset*.044,-1.8,1.8)/shape.xy) * glass.y;
    spectral += downhill*(glass.y*push*.16/shape.xy);
    float4 middle = sampleAt(center);
    float3 refracted = float3(sampleAt(center + spectral).r, middle.g, sampleAt(center - spectral).b);

    float3 color = refracted;
    float face = smoothstep(0, .082, bulk);
    if (glass.w > 0 && bulk > 0) {
        float4 diffuse = tex2Dlod(diffuseScene,float4(saturate(center),0,0));
        float haze = saturate(.68+glass.w*.28)*(1-smoothstep(.04,.91,envelope)*.85);
        color = lerp(refracted,diffuse.rgb,haze*diffuse.a);
    }
    float luma = dot(color, float3(0.213, 0.715, 0.072));
    color = saturate(lerp(luma.xxx, color, 1.12) * 1.035);

    // Directional glint, broad Fresnel reflection and a small inner caustic.
    float facing = dot(normal, normalize(light.xy));
    float key = saturate(facing);
    float fill = saturate(-facing);
    float contour = 1 - smoothstep(0.14, 1.58, depth);
    float broad = slope * (0.055 + 0.23 * key * key + 0.08 * fill);
    float glint = contour * (0.19 + 0.48 * key + 0.51 * pow(key, 8) + 0.43 * fill);
    float caustic = saturate(1 - 5.8 * abs(envelope - 0.63));
    float glow = saturate(glass.z * (glint + broad + 0.14 * glass.x * caustic * caustic));
    float shadow = glass.x * envelope * (1 - envelope) * (0.14 + 0.31 * fill);
    float ink = glass.x * envelope * (0.88 + 0.12 * envelope);
    float weight = ink * lerp(0.55 - 0.19 * light.z, 0.89, saturate(light.w));
    float edge = smoothstep(.03,.81,envelope);
    if(light.w > 1.5) {
        // A single warped image under the foreground avoids doubled details.
        weight = max(face,smoothstep(0,.42,envelope)*saturate(glass.x*2.8))*smoothstep(0,.12,light.z);
        color = lerp(color,float3(.96,.97,.97),(1-light.z)*(1-.61*edge));
    } else if(light.w > .5) {
        color *= lerp(.77-(1-light.z)*.61,1,edge);
        weight = max(face,weight);
    } else {
        weight = max(weight,face*(.23+.19*light.z)*middle.a);
    }
    float3 rim = lerp(float3(0.78, 0.91, 1.0), float3(1, 0.99, 0.94), key);
    float4 outColor = float4(color, middle.a) * weight;
    outColor = lerp(outColor, float4(0.02, 0.05, 0.085, 1), shadow);
    outColor = lerp(outColor, float4(rim, 1), glow);
    // Paired directional bevels. Major levels carry a restrained warm glint.
    float stroke = (1-smoothstep(.08+.24*major,.91+.32*major,flank))*spacing;
    float litSide = dot(downhill,normalize(light.xy));
    float shoulder = 1-smoothstep(.04,.93,abs(crest+litSide*1.12));
    float incision = density * stroke * (.12+.095*major+.08*relief);
    float spec = density * shoulder * spacing * (.26+.42*major) * field.y * glass.z;
    float4 gold = lerp(float4(.92,.98,1,1),float4(1,.90,.43,1),major*.83);
    outColor = lerp(outColor,float4(.07,.14,.17,1),incision);
    outColor = lerp(outColor,gold,spec);
    return float4(min(outColor.rgb, outColor.aaa), outColor.a) * coverage;
}";

            // Compile the embedded shader once. No external files, downloads,
            // compiler executables or dependency on a developer SDK.
            private static readonly Lazy<byte[]> Bytecode = new Lazy<byte[]>(Compile);
            private static byte[] Compile()
            {
                var text = Encoding.ASCII.GetBytes(Hlsl);
                IBlob code = null, messages = null;
                try
                {
                    int hr = D3DCompile(text, (UIntPtr)text.Length, null, IntPtr.Zero, IntPtr.Zero,
                        "main", "ps_3_0", 0, 0, out code, out messages);
                    if (hr < 0 && messages != null)
                        throw new InvalidOperationException(Marshal.PtrToStringAnsi(messages.Pointer()));
                    Marshal.ThrowExceptionForHR(hr);
                    var bytes = new byte[code.Size().ToUInt32()];
                    Marshal.Copy(code.Pointer(), bytes, 0, bytes.Length);
                    return bytes;
                }
                finally
                {
                    if (messages != null) Marshal.ReleaseComObject(messages);
                    if (code != null) Marshal.ReleaseComObject(code);
                }
            }
            [ComImport, Guid("8BA5FB08-5195-40E2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IBlob
            {
                [PreserveSig] IntPtr Pointer();
                [PreserveSig] UIntPtr Size();
            }
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("d3dcompiler_47.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
            private static extern int D3DCompile(byte[] source, UIntPtr size, string name, IntPtr defines,
                IntPtr includes, string entry, string model, uint flags, uint extra, out IBlob code, out IBlob messages);
        }

        // Wallpaper files are read off the UI thread and shared between windows.
        // Changes are driven by the shell, never by a render loop or a poll.
        private static class Desktop
        {
            private sealed class Monitor
            {
                internal Rect Bounds, Image;
                internal BitmapSource Bitmap;
                internal bool Tile;
            }
            private static readonly HashSet<LiquidLens> Clients = new HashSet<LiquidLens>();
            private static List<Monitor> screens = new List<Monitor>();
            private static bool loading, queued;

            internal static void Join(LiquidLens lens)
            {
                Clients.Add(lens);
                if (Clients.Count == 1) Refresh();
            }
            internal static void Leave(LiquidLens lens)
            {
                Clients.Remove(lens);
                if (Clients.Count == 0) screens.Clear();
            }
            internal static void Refresh()
            {
                if (Clients.Count == 0 || queued) return;
                queued = true;
                Dispatcher ui = Dispatcher.CurrentDispatcher;
                ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    if (loading) return;
                    queued = false;
                    if (Clients.Count == 0) return;
                    loading = true;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        var next = new List<Monitor>();
                        try { Read(next); }
                        catch (Exception) { } // Missing wallpaper leaves only analytic lighting.
                        if (ui.HasShutdownStarted) return;
                        ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                        {
                            loading = false;
                            if (Clients.Count > 0)
                            {
                                screens = next;
                                foreach (var lens in Clients)
                                {
                                    lens.textureDirty = true;
                                    lens.InvalidateVisual();
                                }
                            }
                            if (queued) { queued = false; Refresh(); }
                        }));
                    });
                }));
            }

            internal static Point Paint(DrawingContext dc, Rect window, Rect area)
            {
                Point key = new Point(-.55, -.84);
                double sx = area.Width / window.Width, sy = area.Height / window.Height;
                foreach (var screen in screens)
                {
                    Rect tile = Rect.Intersect(window, screen.Bounds);
                    if (tile.Width <= 0 || tile.Height <= 0) continue;
                    double x = (window.Left + window.Width * .5 - screen.Bounds.Left) / screen.Bounds.Width;
                    double y = (window.Top + window.Height * .5 - screen.Bounds.Top) / screen.Bounds.Height;
                    if (x >= 0 && x <= 1 && y >= 0 && y <= 1)
                        key = new Point(-.27 - .65 * x, -.72 - .38 * y);
                    if (screen.Bitmap == null) continue;
                    Rect map = screen.Image;
                    var brush = new ImageBrush(screen.Bitmap) {
                        Stretch = Stretch.Fill,
                        TileMode = screen.Tile ? TileMode.Tile : TileMode.None,
                        ViewportUnits = BrushMappingMode.RelativeToBoundingBox,
                        Viewport = new Rect((map.Left - tile.Left) / tile.Width, (map.Top - tile.Top) / tile.Height,
                            map.Width / tile.Width, map.Height / tile.Height)
                    };
                    dc.DrawRectangle(brush, null, new Rect((tile.X - window.X) * sx, (tile.Y - window.Y) * sy,
                        tile.Width * sx, tile.Height * sy));
                }
                return key;
            }

            private static Rect Destination(Rect screen, int mode, double w, double h)
            {
                if (mode == 2) return screen; // stretch
                if (mode == 1) return new Rect(0, 0, w, h); // tile from the primary display
                double scale = mode == 0 ? 1 : mode == 3 ? Math.Min(screen.Width / w, screen.Height / h)
                    : Math.Max(screen.Width / w, screen.Height / h);
                w *= scale;
                h *= scale;
                return new Rect(screen.X + (screen.Width - w) * .5, screen.Y + (screen.Height - h) * .5, w, h);
            }

            private static void Read(List<Monitor> result)
            {
                var shell = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(
                    new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")));
                try
                {
                    int position;
                    uint count;
                    shell.GetPosition(out position);
                    shell.GetMonitorDevicePathCount(out count);
                    Rect span = Rect.Empty;
                    var files = new List<string>();
                    for (uint i = 0; i < Math.Min(count, 32); i++)
                    {
                        string id, path = null;
                        Bounds rect;
                        shell.GetMonitorDevicePathAt(i, out id);
                        if (shell.GetMonitorRECT(id, out rect) != 0 || rect.R <= rect.L || rect.B <= rect.T) continue;
                        var screen = new Rect(rect.L, rect.T, rect.R - rect.L, rect.B - rect.T);
                        span.Union(screen);
                        try { shell.GetWallpaper(id, out path); }
                        catch (COMException) { }
                        files.Add(path);
                        result.Add(new Monitor { Bounds = screen, Tile = position == 1 });
                    }
                    var cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
                    var dimensions = new Dictionary<string, Size>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < result.Count; i++)
                    {
                        try
                        {
                            string path = files[i];
                            if (string.IsNullOrWhiteSpace(path) || path.Length < 3 || path[1] != ':' || path[2] != '\\')
                                continue;
                            BitmapSource bitmap;
                            if (!cache.TryGetValue(path, out bitmap))
                            {
                                if (new DriveInfo(path.Substring(0, 3)).DriveType != DriveType.Fixed) continue;
                                Size original;
                                bitmap = Load(path, out original);
                                cache.Add(path, bitmap);
                                dimensions.Add(path, original);
                            }
                            var monitor = result[i];
                            Size size = dimensions[path];
                            monitor.Image = Destination(position == 5 ? span : monitor.Bounds, position, size.Width, size.Height);
                            monitor.Bitmap = bitmap;
                        }
                        catch (Exception) { } // Inaccessible, online-only, or unsupported file.
                    }
                }
                finally { Marshal.ReleaseComObject(shell); }
            }

            private static BitmapSource Load(string path, out Size original)
            {
                const int offline = 0x1000 | 0x40000 | 0x400000;
                if (((int)File.GetAttributes(path) & offline) != 0) throw new IOException();
                byte[] data;
                using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (input.Length == 0 || input.Length > LocalImage.MaxBytes) throw new IOException();
                    data = new byte[input.Length];
                    int offset = 0;
                    while (offset < data.Length)
                    {
                        int n = input.Read(data, offset, data.Length - offset);
                        if (n == 0) throw new EndOfStreamException();
                        offset += n;
                    }
                }
                BitmapImage image = LocalImage.Decode(data, 1440);
                using (var stream = new MemoryStream(data, false))
                {
                    var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                    bool swap = (frame.PixelWidth > frame.PixelHeight) != (image.PixelWidth > image.PixelHeight);
                    original = swap ? new Size(frame.PixelHeight, frame.PixelWidth) : new Size(frame.PixelWidth, frame.PixelHeight);
                }
                return image;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct Bounds { internal int L, T, R, B; }
            [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IDesktopWallpaper
            {
                void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string file);
                void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] out string file);
                void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string id);
                void GetMonitorDevicePathCount(out uint count);
                [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string id, out Bounds bounds);
                void SetBackgroundColor(uint color);
                void GetBackgroundColor(out uint color);
                void SetPosition(int position);
                void GetPosition(out int position);
            }
        }
    }
}
