using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Pixels = System.Drawing.Rectangle;

namespace Relay
{
    // All Explorer access stays out of process. The display surface belongs to Relay.
    // Its pixels are transparent to mouse input, including right-clicks on empty space.
    internal sealed partial class Taskbar : IDisposable
    {
        private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        private readonly DispatcherTimer timer;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly ShellGlass material;
        private readonly IntPtr secondary;
        private LiquidBar liquid;
        private LiveBar scene;
        private bool liveRequested, reducedBlur;
        private Rect livePlate = Rect.Empty;
        [ThreadStatic] private static LiquidBar sample;
        private LiquidBar GlassRim { get { return style == 6 ? liquid : null; } }
        private bool WantsScene { get { return liveRequested && GlassRim != null && GlassRim.Bend > 0; } }
        private int transparency=76,blur=32,tone=0;
        private int texture;
        private long nextMaterial;
        private HwndSource surface;
        private DrawingVisual drawing, liveVisual;
        private bool disposed, enabled, twoRows, hideFullscreen, dirty, scanning, shown;
        private int position, offset, opacity, style, lastPaint = -1;
        private int generation, failedScans, page, pages = 1, nativeStyle;
        private long nextScan, nextPage, nextNative, nextReshow;
        private double dpi, drawnScale;
        private Rectangle taskRect;
        private IntPtr tray, foreground;
        private bool xaml, accentFailed, hasOriginal, otherManager;
        private long nextManagerCheck;
        private Accent original;
        private List<Space> scannedSpaces, spaces;
        private Space? startButton, searchButton;
        private TaskbarLauncher launcher;
        private Action<Pixels> onLaunch;
        private Action<int> onMoved;
        private readonly DispatcherTimer dragFrame;
        private int dragInset = -1;
        private long launchValidUntil, retryLaunch;
        private bool launchAllowed;
        private int launchPosition, launchInset;
        private string launchState;
        private List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
        private readonly Dictionary<string, double> widths = new Dictionary<string, double>();
        public string Status { get; private set; }

        internal Taskbar(ShellGlass service, IntPtr secondaryWindow)
        {
            material = service;
            secondary = secondaryWindow;
            Status = "已关闭";
            timer = new DispatcherTimer(DispatcherPriority.Background, ui);
            timer.Interval = TimeSpan.FromMilliseconds(320);
            timer.Tick += Tick;
            // Coalesce high-rate mouse movement; never poll when at rest.
            dragFrame = new DispatcherTimer(DispatcherPriority.Render, ui);
            dragFrame.Interval = TimeSpan.FromMilliseconds(16);
            dragFrame.Tick += DragFrame;
        }

        internal Pixels LauncherBounds { get { return launcher == null ? Pixels.Empty : launcher.Bounds; } }
        internal int LauncherFraction
        {
            get
            {
                Pixels b = LauncherBounds;
                return b.IsEmpty ? -1 : TaskbarLauncher.Fraction(b.Left + b.Width * .5, taskRect.Left, taskRect.Width);
            }
        }
        internal string LauncherStatus { get { return onLaunch == null ? "开始按钮已关闭" : launchState ?? Status; } }

        // Apply alongside SetLiquid, before Configure. Metric visibility and
        // the selected taskbar material do not control the launch button.
        internal void SetLauncher(bool on, Action<Pixels> toggle, int position = 0, int inset = 0, Action<int> moved = null)
        {
            if (disposed) return;
            bool before = onLaunch != null;
            onLaunch = on ? toggle : null;
            onMoved = onLaunch != null ? moved : null;
            if (position < 0 || position > 3) position = 0;
            inset = Math.Max(0, Math.Min(position == 3 ? 10000 : 600, inset));
            if (inset != launchInset) { launchInset = inset; dirty = true; }
            if (position != launchPosition)
            {
                launchPosition = position;
                nextScan = 0;
                dirty = true;
            }
            if (before == (onLaunch != null)) return;
            launchState = "正在定位任务栏";
            dirty = true;
            launchAllowed = false;
            launchValidUntil = retryLaunch = nextScan = 0;
            generation++;
            if (onLaunch == null && launcher != null) { launcher.Dispose(); launcher = null; }
            dragInset = -1;
            dragFrame.Stop();
        }

        private void DragFrame(object sender, EventArgs e)
        {
            dragFrame.Stop();
            if (!disposed && onLaunch != null) Refresh();
        }

        private void Drag(double center, bool released)
        {
            if (disposed || onLaunch == null || !launchAllowed) return;
            if (double.IsNaN(center))
            {
                // Capture was stolen or the source disappeared. Revert without
                // storing a new preference or re-entering a running placement.
                if (dragInset >= 0) { dragInset = -1; dragFrame.Start(); }
                return;
            }
            int wanted = TaskbarLauncher.Fraction(center, taskRect.Left, taskRect.Width);
            if (wanted < 0 || (wanted == dragInset && !released)) return;
            dragInset = wanted;
            if (!released) { dragFrame.Start(); return; }
            dragFrame.Stop();
            Refresh();
            int actual = LauncherFraction;
            bool valid = dragInset >= 0 && actual >= 0 && launchAllowed && clock.ElapsedMilliseconds < launchValidUntil;
            dragInset = -1;
            if (!valid) return;
            launchPosition = 3;
            launchInset = actual;
            if (onMoved != null) onMoved(actual);
        }

        private void Launch()
        {
            Pixels anchor = LauncherBounds;
            if (disposed || onLaunch == null || anchor.IsEmpty) return;
            // The foreground app or taskbar geometry might have changed between
            // the last timer tick and mouse-up. Never launch on stale geometry.
            Refresh();
            if (!disposed && onLaunch != null && launchAllowed && anchor == LauncherBounds &&
                clock.ElapsedMilliseconds < launchValidUntil) onLaunch(anchor);
        }

        public void SetLiquid(bool enabled, int refraction, int edge, int dispersion, int highlight, bool live = false, int center = 62, int relief = 72)
        {
            bool want = enabled && refraction > 0 && live;
            if (disposed || (liveRequested == want && (enabled ? liquid != null && liquid.Matches(refraction, edge, dispersion, highlight, center, relief) : liquid == null))) return;
            if (!want) EndScene();
            liveRequested = want;
            liquid = enabled ? new LiquidBar(refraction, edge, dispersion, highlight, center, relief) : null;
            dirty = true;
        }

        public void Configure(bool visible, int position, int offset, bool twoRows, int opacity, int style, bool hideFullscreen,
                              int transparency=76,int blur=32,int tone=0,int contours=76)
        {
            if (disposed) return;
            if (PlatformSupport.IsWindows10 && (this.transparency!=transparency || this.blur!=blur || this.tone!=tone))
            {
                nextNative = 0;
                accentFailed = false;
            }
            this.transparency=transparency;this.blur=blur;this.tone=tone;
            texture=style==0?0:Math.Max(0,Math.Min(100,contours));
            if(style!=6){EndScene(false);material.Remove(tray);}
            if (this.style != style) { RestoreAccent(); accentFailed = false; }
            if (this.twoRows != twoRows || this.position != position || this.offset != offset || enabled != visible)
                RestartPages();
            if (enabled != visible)
            {
                nextScan = 0;
                if (onLaunch == null) { generation++; scannedSpaces = spaces = null; }
            }
            enabled = visible;
            this.position = position;
            this.offset = Math.Max(0, offset);
            this.twoRows = twoRows;
            this.opacity = Math.Max(0, Math.Min(100, opacity));
            this.style = style;
            this.hideFullscreen = hideFullscreen;
            dirty = true;
            if (visible || style != 0 || onLaunch != null) timer.Start();
            else timer.Stop();
            Refresh();
        }

        public void Update(List<KeyValuePair<string,string>> data)
        {
            if (disposed || data == null) return;
            bool changed = data.Count != items.Count;
            for (int i = 0; !changed && i < data.Count; i++)
                changed = items[i].Key != data[i].Key;
            if (changed) RestartPages();
            items = new List<KeyValuePair<string,string>>(data);
            if (enabled) { dirty = true; Refresh(); }
        }

        private void RestartPages()
        {
            widths.Clear();
            page = 0;
            pages = 1;
            nextPage = clock.ElapsedMilliseconds + 4000;
        }

        private void Tick(object sender, EventArgs e) { Refresh(); }

        private void Refresh()
        {
            if (disposed) return;
            try { Place(); }
            catch (Exception ex)
            {
                Hide();
                Status = "任务栏暂不可用 · " + ex.GetType().Name;
            }
        }

        private void Place()
        {
            launchState = null;
            if (!enabled && style == 0 && onLaunch == null) { ReleaseSurface(); Status = "已关闭"; return; }
            IntPtr found = secondary == IntPtr.Zero ? TaskbarWindows.Primary() :
                TaskbarWindows.IsTray(secondary) ? secondary : IntPtr.Zero;
            Rectangle rc;
            if (found == IntPtr.Zero || !GetWindowRect(found, out rc) || !IsWindowVisible(found))
            {
                Hide();
                material.Remove(tray);
                if (found != tray) { RestoreAccent(); tray = IntPtr.Zero; }
                Status = "等待系统任务栏";
                return;
            }
            long now = clock.ElapsedMilliseconds;
            if (found != tray)
            {
                EndScene(false);
                material.Remove(tray);
                RestoreAccent();
                tray = found;
                accentFailed = false;
                nextManagerCheck = 0;
                taskRect = new Rectangle();
            }
            // The taskbar HWND can precede its XAML bridge during hot-plug.
            bool hasXaml = PlatformSupport.IsWindows11 && (HasXaml(tray) ||
                (secondary != IntPtr.Zero && HasXaml(TaskbarWindows.Primary())));
            if (xaml != hasXaml)
            {
                if (!hasXaml) material.Remove(tray);
                else RestoreAccent();
                nextMaterial = 0;
                xaml = hasXaml;
            }
            MonitorInfo mi = new MonitorInfo();
            mi.Size = Marshal.SizeOf(mi);
            if (!GetMonitorInfo(MonitorFromWindow(tray, 2), ref mi) || IsCloaked(tray) ||
                mi.Bounds.Bottom + 1 < rc.Bottom || mi.Bounds.Top - 1 > rc.Top || rc.Height < 16 || IsIconic(tray))
            {
                Hide(); Status = "跟随任务栏隐藏"; return;
            }
            if (rc.Width < rc.Height)
            {
                Hide(); RestoreAccent(); material.Remove(tray); Status = "仅支持横向任务栏"; return;
            }
            IntPtr fg = GetForegroundWindow();
            if (foreground != fg) { foreground = fg; nextScan = Math.Min(nextScan, now + 180); }
            bool full = false, maximized = false;
            Rectangle fgRect;
            if (fg != IntPtr.Zero && fg != tray && GetWindowRect(fg, out fgRect))
            {
                maximized = MonitorFromWindow(fg, 2) == MonitorFromWindow(tray, 2) && IsZoomed(fg);
                if (fgRect.Covers(mi.Bounds))
                {
                    StringBuilder cls = new StringBuilder(128);
                    GetClassName(fg, cls, cls.Capacity);
                    string name = cls.ToString();
                    full = name != "Progman" && name != "WorkerW" && name != "Shell_SecondaryTrayWnd" && name != "Shell_TrayWnd";
                }
            }
            if (hideFullscreen && full) { Hide(); Status = "全屏时已隐藏"; return; }
            // A clickable control must never float over a full-screen app,
            // even if the user explicitly keeps the click-through strip.
            bool allow = onLaunch != null && !full && now >= retryLaunch && (mi.Flags & 1) != 0 &&
                rc.Left >= mi.Bounds.Left - 1 && rc.Right <= mi.Bounds.Right + 1;
            if (launchAllowed != allow)
            {
                generation++; nextScan = launchValidUntil = 0;
                launchAllowed = allow;
                dirty = true;
            }
            double scale;
            try { scale = Math.Max(96, GetDpiForWindow(tray)) / 96.0; }
            catch (EntryPointNotFoundException) { scale = 1.0; }
            bool moved = !taskRect.Equals(rc) || Math.Abs(scale - dpi) > 0.001;
            if (moved)
            {
                EndScene(false);
                generation++;
                dpi = scale;
                taskRect = rc;
                scannedSpaces = spaces = null;
                launchValidUntil = nextScan = 0;
                dirty = true;
                RestartPages();
            }
            int paint = style == 3 ? (maximized ? 2 : 1) : style;
            string note = "";
            if(style==6)
            {
                paint=0;
                if(xaml){
                    bool sync=now>=nextMaterial;
                    if(sync)nextMaterial=now+30000;
                    // Preserve fine features for refraction. The live strip restores
                    // diffusion selectively in the flat parts of the lens.
                    reducedBlur = WantsScene && scene != null && scene.Ready;
                    int nativeBlur = reducedBlur ? (int)Math.Round(blur * .20) : blur;
                    material.Set(tray,transparency,nativeBlur,tone,sync);
                    note=material.GetStatus(tray);
                    if (reducedBlur && note.StartsWith("毛玻璃  ", StringComparison.Ordinal))
                        note = "毛玻璃  " + transparency + "%  /  " + blur + " px";
                }else if(PlatformSupport.IsWindows10){
                    if(TryAccent(style,now))
                        note="毛玻璃  "+transparency+"%  /  "+(blur>0?"系统模糊":"无模糊");
                    else if(otherManager)note="其他任务栏美化程序正在运行";
                    else if(SystemParameters.HighContrast)note="高对比度 · 使用系统材质";
                    else {paint=2;note="任务栏玻璃不可用 · 已用石墨着色";}
                }else note="可调毛玻璃需 Windows 11 XAML 任务栏";
            }
            if (style == 4 || style == 5)
            {
                if (xaml || !TryAccent(style, now))
                {
                    paint = style == 4 ? 1 : 2;
                    note = (xaml ? "XAML" : "原生效果不可用") + (paint == 1 ? " · 已用工业黄线" : " · 已用石墨着色");
                }
                else paint = 0;
            }
            bool requested = enabled && items.Count != 0;
            if ((requested || texture>0 || WantsScene || launchAllowed) && !scanning && now >= nextScan) Scan(tray, rc);
            var area = new Pixels(rc.Left, rc.Top, rc.Width, rc.Height);
            bool dragging = dragInset >= 0;
            Pixels button = TaskbarLauncher.Allocate(scannedSpaces, area, dpi,
                launchAllowed && now < launchValidUntil, requested, dragging ? 3 : launchPosition, startButton, searchButton,
                out spaces, out launchState, dragging ? dragInset : launchInset);
            if (button.IsEmpty) dragInset = -1;
            if (full) launchState = "全屏时已隐藏";
            else if (now < retryLaunch) launchState = "开始按钮暂不可用";
            else if (!launchAllowed) launchState = "等待主屏任务栏";
            else if (now >= launchValidUntil) launchState = "正在定位任务栏";
            if (button != LauncherBounds)
            {
                // Moving an existing HWND preserves capture. Hiding it between
                // two drag frames would terminate the gesture on its first move.
                if (launcher != null && (!dragging || button.IsEmpty)) launcher.Hide();
                dirty = true;
            }
            if (pages > 1 && now >= nextPage)
            {
                page = (page + 1) % pages;
                nextPage = now + 4000;
                dirty = true;
            }
            bool available = requested && spaces != null && spaces.Count > 0;
            if (!available && paint == 0 && texture==0 && GlassRim==null) HideSurface();
            else
            {
                if (surface != null && now >= nextReshow && IsCloaked(surface.Handle))
                {
                    // A virtual desktop change can cloak tool windows on the old desktop.
                    ReleaseSurface();
                    nextReshow = now + 2000;
                }
                if (surface == null) CreateSurface(rc);
                double targetScale = surface.CompositionTarget.TransformToDevice.M11;
                if (dirty || paint != lastPaint || !shown || drawnScale != targetScale)
                {
                    Draw(paint, available, targetScale);
                    drawnScale = targetScale;
                    dirty = false;
                    lastPaint = paint;
                }
                // Do not steal focus or move ahead of other topmost windows on each refresh.
                if (!shown || moved || !IsWindowVisible(surface.Handle) || IsIconic(surface.Handle) || IsBehindTray())
                {
                    if (IsIconic(surface.Handle)) ShowWindow(surface.Handle, 4);
                    SetWindowPos(surface.Handle, new IntPtr(-1), rc.Left, rc.Top, rc.Width, rc.Height, 0x0050);
                    shown = true;
                }
                if (WantsScene && shown && IsWindowVisible(surface.Handle) && !IsCloaked(surface.Handle))
                {
                    if (scene == null) scene = new LiveBar(liveVisual);
                    scene.Configure(rc.Width, rc.Height, dpi, surface.CompositionTarget.TransformToDevice.M11,
                                    GlassRim, livePlate, spaces, blur);
                    scene.Open(surface.Handle);
                }
                else EndScene();
            }
            if (!button.IsEmpty)
            {
                try
                {
                    if (launcher == null) launcher = new TaskbarLauncher(Launch, Drag);
                    launcher.Place(button, tray, shown ? surface.Handle : IntPtr.Zero, rc.Top <= mi.Bounds.Top + 1);
                    if (LauncherBounds.IsEmpty) launchState = "开始按钮暂不可用";
                }
                catch (Exception)
                {
                    // A launcher materialization failure should not take the
                    // performance strip or the rest of the taskbar down.
                    if (launcher != null) { launcher.Dispose(); launcher = null; }
                    retryLaunch = now + 6000;
                    launchState = "开始按钮暂不可用";
                    dirty = true;
                }
            }
            string state = !enabled ? "数据条已关闭" : !requested ? "未选择指标" :
                spaces == null ? "正在定位空闲区" : !available ? "未找到空闲区" :
                pages > 1 ? "数据轮播 " + (page + 1) + "/" + pages : "数据条显示中";
            if (GlassRim != null && note.StartsWith("毛玻璃  ", StringComparison.Ordinal)) note = "液态玻璃  " + note.Substring(5);
            if (scene != null) note += scene.Ready ? " · 实时折射" : scene.Failed ? " · 静态回退" : " · 等待画面";
            if (onLaunch != null && now < retryLaunch) state += " · 开始按钮暂不可用";
            else if (onLaunch != null && LauncherBounds.IsEmpty && !full)
                state += scannedSpaces == null ? " · 正在定位开始按钮" : " · 开始按钮等待空闲区";
            else if (!enabled && !LauncherBounds.IsEmpty) state += " · 开始按钮已显示";
            Status = note.Length == 0 ? state : state + " · " + note;
        }

        private void CreateSurface(Rectangle r)
        {
            HwndSourceParameters p = new HwndSourceParameters("Relay Taskbar");
            p.WindowStyle = unchecked((int)0x80000000); // WS_POPUP
            p.ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20 | 0x08; // NOACTIVATE, TOOLWINDOW, TRANSPARENT, TOPMOST
            p.UsesPerPixelOpacity = true;
            p.SetPosition(r.Left, r.Top);
            p.SetSize(r.Width, r.Height);
            surface = new HwndSource(p);
            surface.SizeToContent = SizeToContent.Manual;
            surface.CompositionTarget.BackgroundColor = Colors.Transparent;
            var root = new ContainerVisual();
            liveVisual = new DrawingVisual();
            drawing = new DrawingVisual();
            root.Children.Add(liveVisual);
            root.Children.Add(drawing);
            surface.RootVisual = root;
            dirty = true;
        }

        private bool IsBehindTray()
        {
            IntPtr hwnd = surface.Handle;
            for (int count = 0; count < 32; count++)
            {
                hwnd = GetWindow(hwnd, 3); // GW_HWNDPREV
                if (hwnd == IntPtr.Zero) break;
                if (hwnd == tray) return true;
            }
            return false;
        }

        private static bool IsCloaked(IntPtr hwnd)
        {
            int flags;
            return DwmGetWindowAttribute(hwnd, 14, out flags, 4) == 0 && flags != 0;
        }

        private void EndScene(bool restore = true)
        {
            if (scene != null) { scene.Dispose(); scene = null; }
            if (restore && reducedBlur && !disposed && style == 6 && xaml && tray != IntPtr.Zero)
                material.Set(tray, transparency, blur, tone);
            reducedBlur = false;
        }

        private void Hide()
        {
            dragInset = -1;
            dragFrame.Stop();
            if (launcher != null) launcher.Hide();
            launchState = null;
            if (launchAllowed)
            {
                launchAllowed = false;
                launchValidUntil = nextScan = 0;
                generation++;
            }
            HideSurface();
        }

        private void HideSurface()
        {
            EndScene();
            if (shown && surface != null) ShowWindow(surface.Handle, 0);
            shown = false;
        }

        private void ReleaseSurface()
        {
            EndScene();
            if (surface != null) surface.Dispose();
            surface = null;
            drawing = liveVisual = null;
            shown = false;
        }

        internal struct Space
        {
            public double Left, Right;
            public double Width { get { return Right - Left; } }
            public Space(double l, double r) { Left = l; Right = r; }
        }

        // Only cache button geometry. Do this on an MTA worker so a busy Explorer cannot
        // stall the UI. Never read labels or titles of pinned/running applications.
        private void Scan(IntPtr hwnd, Rectangle rect)
        {
            int version = generation;
            double scale = dpi;
            bool locate = onLaunch != null;
            long started = clock.ElapsedMilliseconds;
            scanning = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Space> found = null;
                Space? start = null, search = null;
                try { found = GetSpaces(hwnd, rect, scale, locate, secondary != IntPtr.Zero, out start, out search); }
                catch (Exception) { /* retry after Explorer completes layout */ }
                if (ui.HasShutdownStarted) return;
                ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    scanning = false;
                    if (disposed || generation != version || hwnd != tray) return;
                    long now = clock.ElapsedMilliseconds;
                    if (found == null || (launchAllowed && now - started >= 2700))
                    {
                        launchValidUntil = 0;
                        if (++failedScans >= 2 || launchAllowed || PlatformSupport.IsWindows10 || secondary != IntPtr.Zero)
                            scannedSpaces = new List<Space>();
                        nextScan = now + (launchAllowed ? 850 : 1800);
                    }
                    else
                    {
                        failedScans = 0;
                        scannedSpaces = found;
                        startButton = start;
                        searchButton = search;
                        launchValidUntil = started + 2700;
                        nextScan = launchAllowed || PlatformSupport.IsWindows10 || secondary != IntPtr.Zero ?
                            Math.Max(now + 350, started + 1400) : now + 3800;
                    }
                    dirty = true;
                    if (enabled || texture>0 || WantsScene || onLaunch != null) Refresh();
                }));
            });
        }

        private static List<Space> GetSpaces(IntPtr hwnd, Rectangle rect, double scale, bool locate, bool secondary,
                                             out Space? start, out Space? search)
        {
            if (PlatformSupport.IsWindows10)
                return Win10Taskbar.GetSpaces(hwnd, new Pixels(rect.Left, rect.Top, rect.Width, rect.Height),
                                               scale, locate, out start, out search, secondary);
            start = search = null;
            List<Space> occupied = new List<Space>();
            var root = AutomationElement.FromHandle(hwnd);
            var cache = new CacheRequest();
            cache.Add(AutomationElement.ControlTypeProperty);
            cache.Add(AutomationElement.ClassNameProperty);
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.IsOffscreenProperty);
            if (locate || secondary) cache.Add(AutomationElement.AutomationIdProperty);
            cache.AutomationElementMode = AutomationElementMode.None;
            bool hasButtons = false;
            using (cache.Activate())
            {
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition))
                {
                    var data = e.Cached;
                    Rect box = data.BoundingRectangle;
                    if (data.IsOffscreen || box.IsEmpty || box.Width < 2 || box.Height < 4 ||
                        box.Bottom <= rect.Top || box.Top >= rect.Bottom || box.Right <= rect.Left ||
                        box.Left >= rect.Right || box.Width >= rect.Width * 0.90) continue;
                    var type = data.ControlType;
                    // On Win11 both are ToggleButton controls. Identify the
                    // shell automation IDs without reading localized labels.
                    bool isStart = data.ClassName == "Start" || data.ClassName == "StartButton" ||
                        data.ClassName == "Taskbar.StartButton" || ((locate || secondary) && data.AutomationId == "StartButton");
                    bool isSearch = data.ClassName == "SearchButton" || ((locate || secondary) && data.AutomationId == "SearchButton");
                    bool trayArea = data.ClassName == "TrayNotifyWnd" || data.ClassName == "ClockButton" ||
                        data.ClassName == "SystemTray.DateTimeIcon" || isStart || isSearch;
                    if (!trayArea && (type == ControlType.Pane || type == ControlType.Group ||
                        type == ControlType.ToolBar || type == ControlType.List || type == ControlType.Window)) continue;
                    if (type == ControlType.Button || type == ControlType.ListItem || type == ControlType.MenuItem ||
                        (secondary && (isStart || type == ControlType.CheckBox || type == ControlType.SplitButton)))
                        hasButtons = true;
                    var area = new Space((box.Left - rect.Left) / scale, (box.Right - rect.Left) / scale);
                    if (isStart) start = area;
                    if (isSearch) search = area;
                    occupied.Add(area);
                }
            }
            if (!hasButtons) return null;
            // Classic shells and partially loaded XAML layouts can expose
            // native children before the corresponding UIA descendants.
            foreach (var name in new[] { "Start", "StartButton", "SearchButton", "TrayNotifyWnd" })
            {
                IntPtr child = FindWindowEx(hwnd, IntPtr.Zero, name, null);
                Rectangle bounds;
                if (child == IntPtr.Zero || !IsWindowVisible(child) || !GetWindowRect(child, out bounds) ||
                    bounds.Width < 2 || bounds.Height < 2 || bounds.Right <= rect.Left || bounds.Left >= rect.Right ||
                    bounds.Bottom <= rect.Top || bounds.Top >= rect.Bottom) continue;
                var area = new Space((bounds.Left - rect.Left) / scale, (bounds.Right - rect.Left) / scale);
                if ((name == "Start" || name == "StartButton") && !start.HasValue) start = area;
                if (name == "SearchButton" && !search.HasValue) search = area;
                occupied.Add(area);
            }
            return FreeSpaces(occupied, rect.Width / scale, secondary);
        }

        internal static List<Space> FreeSpaces(List<Space> occupied, double width, bool secondary)
        {
            var blocks = new List<Space>(occupied);
            // Secondary trays may omit their clock and widgets from the UIA
            // tree. Leave both ends clear even when those controls are missing.
            if (secondary)
            {
                blocks.Add(new Space(0, 52));
                blocks.Add(new Space(Math.Max(0, width - 108), width));
            }
            blocks.Sort(delegate(Space a, Space b) { return a.Left.CompareTo(b.Left); });
            double left = 0;
            List<Space> gaps = new List<Space>();
            blocks.Add(new Space(width, width));
            foreach (Space box in blocks)
            {
                // Keep short intervals for the launcher. Allocation applies
                // the original 84 DIP minimum to telemetry after reservation.
                if (box.Left - left >= 40) gaps.Add(new Space(left + 8, box.Left - 8));
                left = Math.Max(left, box.Right);
            }
            return gaps;
        }

        private static LiquidBar SampleLens(int refraction, int edge, int dispersion, int highlight, int center, int relief)
        {
            if (sample == null || !sample.Matches(refraction, edge, dispersion, highlight, center, relief))
                sample = new LiquidBar(refraction, edge, dispersion, highlight, center, relief);
            return sample;
        }

        internal static Brush LiquidPreview(int refraction, int edge, int dispersion, int highlight, int contours, int center=62, int relief=72)
        {
            return SampleLens(refraction, edge, dispersion, highlight, center, relief).Preview(contours);
        }

        internal static DrawingImage Preview(List<KeyValuePair<string,string>> data, bool two, int opacity,
            bool liquid=false, int refraction=62, int edge=56, int dispersion=35, int highlight=72, int center=62, int relief=72){
            if(data.Count==0)return null;
            var strip=new CompactMetrics(data,two,opacity,1,new Dictionary<string,double>(),desktop:false);
            var group=new DrawingGroup();
            int n=Math.Min(6,strip.Count);
            using(var dc=group.Open())strip.Paint(dc,0,n,strip.Width(0,n),two?40:29,0,n<strip.Count?2:1,
                liquid?SampleLens(refraction,edge,dispersion,highlight,center,relief):null);
            var img=new DrawingImage(group);img.Freeze();return img;
        }

        private void Draw(int paint, bool bar, double targetScale)
        {
            double w = taskRect.Width / dpi, h = taskRect.Height / dpi;
            using (var dc = drawing.RenderOpen())
            {
                // Correct for hosts whose WPF system DPI differs from this monitor's DPI.
                double factor = dpi / targetScale;
                dc.PushTransform(new ScaleTransform(factor, factor));
                if (paint == 1)
                {
                    dc.DrawRectangle(CompactMetrics.ColorBrush(0xe3181c20), null, new Rect(0, 0, w, 3));
                    dc.DrawRectangle(CompactMetrics.ColorBrush(0x9effe338), null, new Rect(0, 0, w, 1));
                    for (int i = 0; i < 7; i++)
                    {
                        CompactMetrics.Slash(dc, 8 + 9 * i, 0, 5, 3, 2);
                        CompactMetrics.Slash(dc, w - 68 + 9 * i, 0, 5, 3, 2);
                    }
                }
                else if (paint == 2)
                {
                    dc.DrawRectangle(CompactMetrics.ColorBrush(0x3710161c), null, new Rect(0, 0, w, h));
                    dc.DrawRectangle(CompactMetrics.ColorBrush(0xbc545d64), null, new Rect(0, 0, w, 1));
                }
                if (bar) DrawData(dc, h);
                else Backdrop(dc,w,h,Rect.Empty);
                dc.Pop();
            }
        }

        private void Backdrop(DrawingContext dc, double w, double h, Rect plate)
        {
            livePlate = plate;
            var lens = GlassRim;
            if (lens != null) lens.Prepare(w,h,dpi,plate,texture>0);
            if (texture>0) DrawContours(dc,w,h);
            if (lens != null) lens.Rim(dc,new Rect(0,0,w,h));
        }

        private void DrawContours(DrawingContext dc,double w,double h)
        {
            // Preserve a continuous map under the glass plate. Reduce its contrast
            // near shell icons, notification text and the clock.
            var mask=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            Color dim=Color.FromArgb(35,255,255,255);
            mask.GradientStops.Add(new GradientStop(dim,0));
            if(spaces!=null)foreach(var gap in spaces){
                double ramp=Math.Min(24,gap.Width/4);
                mask.GradientStops.Add(new GradientStop(dim,gap.Left/w));
                mask.GradientStops.Add(new GradientStop(Colors.White,(gap.Left+ramp)/w));
                mask.GradientStops.Add(new GradientStop(Colors.White,(gap.Right-ramp)/w));
                mask.GradientStops.Add(new GradientStop(dim,gap.Right/w));
            }
            mask.GradientStops.Add(new GradientStop(dim,1));
            mask.Freeze();
            dc.PushOpacity(texture/100d);
            dc.PushOpacityMask(mask);
            if (GlassRim != null) GlassRim.Map(dc,new Rect(0,0,w,h));
            else dc.DrawRectangle(Contours.TaskbarTexture,null,new Rect(0,0,w,h));
            dc.Pop();dc.Pop();
        }

        private void DrawData(DrawingContext dc, double h)
        {
            int rows = twoRows && h >= 36 ? 2 : 1;
            var strip = new CompactMetrics(items, rows==2, opacity, dpi, widths, desktop:false);
            double total=strip.Width(0,strip.Count);
            Space gap = spaces[position == 0 ? 0 : spaces.Count - 1];
            for (int i = 0; i < spaces.Count; i++)
            {
                Space s = spaces[position == 0 ? i : spaces.Count - i - 1];
                if (s.Width > gap.Width) gap = s;
                if (s.Width >= total + offset) { gap = s; break; }
            }
            double indent = Math.Max(0, Math.Min(offset, gap.Width - Math.Min(total, 150)));
            var starts = strip.Breaks(gap.Width - indent);
            if (pages != starts.Count - 1) { page = 0; nextPage = clock.ElapsedMilliseconds + 4000; }
            pages = starts.Count - 1;
            int first = starts[page], end = starts[page + 1];
            double width = strip.Width(first, end);
            double fit = Math.Min(1, (gap.Width - indent) / width);
            double x = position == 0 ? gap.Left + indent : gap.Right - indent - width * fit;
            double height = Math.Min(h - 4, rows == 1 ? 29 : 40);
            double top = Math.Round((h - height) / 2);
            x = Math.Round(x * dpi) / dpi;
            Backdrop(dc,taskRect.Width/dpi,h,opacity>0 || WantsScene ? new Rect(x,top,width*fit,height) : Rect.Empty);
            dc.PushTransform(new TranslateTransform(x, top));
            dc.PushTransform(new ScaleTransform(fit, 1));
            strip.Paint(dc, first, end, width, height, page, pages, GlassRim);
            dc.Pop();
            dc.Pop();
        }

        // Modern taskbar visuals use XAML brushes. Do not attempt to reach into Explorer.
        // On the classic shell use a window accent, saving its previous value when available.
        private static bool HasXaml(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            return FindWindowEx(hwnd, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null) != IntPtr.Zero ||
                FindWindowEx(hwnd, IntPtr.Zero, "Microsoft.UI.Content.DesktopChildSiteBridge", null) != IntPtr.Zero;
        }

        private bool TryAccent(int requested, long now)
        {
            if (PlatformSupport.IsWindows10)
            {
                if (SystemParameters.HighContrast) { RestoreAccent(); return false; }
                if (now >= nextManagerCheck)
                {
                    nextManagerCheck = now + 15000;
                    try { otherManager = ShellGlass.OtherManager(); }
                    catch (Exception) { otherManager = false; }
                }
                // Another manager now owns the taskbar. Do not overwrite its
                // policy with ours, including when RELAY later exits.
                if (otherManager) { nativeStyle = 0; hasOriginal = false; return false; }
            }
            if (accentFailed && (!PlatformSupport.IsWindows10 || now < nextNative)) return false;
            if (requested == nativeStyle && now < nextNative) return true;
            try
            {
                if (nativeStyle == 0)
                {
                    try { hasOriginal = Attribute(tray, false, ref original); }
                    catch (EntryPointNotFoundException) { hasOriginal = false; }
                }
                Accent policy = new Accent();
                policy.Flags = 2;
                if (requested == 6)
                {
                    policy.State = Win10Taskbar.AccentState(blur);
                    policy.Color = ShellGlass.Tint(transparency, tone, tone == 0 && ShellGlass.LightTheme());
                }
                else
                {
                    policy.State = requested == 4 ? 2 : PlatformSupport.IsWindows10 ? 3 : 4;
                    policy.Color = requested == 4 ? 0x001c1714u : 0x98211b18u;
                }
                if (Attribute(tray, true, ref policy))
                {
                    accentFailed = false;
                    nativeStyle = requested;
                    nextNative = now + 3000;
                    return true;
                }
            }
            catch (EntryPointNotFoundException) { }
            accentFailed = true;
            nextNative = now + 15000;
            RestoreAccent();
            return false;
        }

        private static bool Attribute(IntPtr hwnd, bool write, ref Accent policy)
        {
            Composition data = new Composition();
            data.Type = 19; // WCA_ACCENT_POLICY
            data.Size = new IntPtr(Marshal.SizeOf(policy));
            data.Data = Marshal.AllocHGlobal(data.Size);
            try
            {
                if (write)
                {
                    Marshal.StructureToPtr(policy, data.Data, false);
                    return SetWindowCompositionAttribute(hwnd, ref data);
                }
                Marshal.StructureToPtr(new Accent(), data.Data, false);
                if (!GetWindowCompositionAttribute(hwnd, ref data)) return false;
                policy = (Accent)Marshal.PtrToStructure(data.Data, typeof(Accent));
                return true;
            }
            finally { Marshal.FreeHGlobal(data.Data); }
        }

        private void RestoreAccent()
        {
            if (nativeStyle == 0) return;
            nativeStyle = 0;
            if (!TaskbarWindows.IsTray(tray)) return;
            try
            {
                if (hasOriginal && Attribute(tray, true, ref original)) return;
            }
            catch (EntryPointNotFoundException) { }
            PostMessage(tray, 0x031E, new IntPtr(1), IntPtr.Zero); // WM_DWMCOMPOSITIONCHANGED
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            timer.Stop();
            timer.Tick -= Tick;
            dragFrame.Stop();
            dragFrame.Tick -= DragFrame;
            onMoved = null;
            onLaunch = null;
            if (launcher != null) { launcher.Dispose(); launcher = null; }
            EndScene(false);
            material.Remove(tray);
            RestoreAccent();
            ReleaseSurface();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rectangle
        {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
            internal bool Covers(Rectangle monitor)
            {
                return Left <= monitor.Left && Top <= monitor.Top &&
                    Right >= monitor.Right && Bottom >= monitor.Bottom;
            }
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public Rectangle Bounds, Work; public int Flags; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Accent { public int State, Flags; public uint Color; public int Animation; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Composition { public int Type; public IntPtr Data, Size; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rectangle rect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern int GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref Composition data);
        [DllImport("user32.dll")] private static extern bool GetWindowCompositionAttribute(IntPtr hwnd, ref Composition data);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    }
}
