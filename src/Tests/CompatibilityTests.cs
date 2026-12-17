#if RELAY_COMPAT_TEST
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;
using Space = Relay.Taskbar.Space;

namespace Relay
{
    // Exercise the real controls and layout without showing a window, touching
    // Explorer, or invoking the normal tray / sensors / network entry points.
    internal partial class Main
    {
        static IEnumerable<T> DescendantsOf<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent is T) yield return (T)parent;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                foreach (var item in DescendantsOf<T>(VisualTreeHelper.GetChild(parent, i))) yield return item;
        }

        void PageCheck(int id, Size size, string suffix = "")
        {
            Navigate(id);
            for (int i = 0; i < 3; i++)
            {
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                RefreshUI();
            }
            if (IsVisible || started || bar != null || mini != null || island != null ||
                terminal != null || nativeTerminal != null || lyricWindow != null)
                throw new Exception("Unexpected desktop activity on page " + id);
            if (body.Content == null || body.ViewportWidth <= 0 || body.ViewportHeight <= 0)
                throw new Exception("Page did not render: " + id);
            if (id == 15 || id == 12 || id == 16)
            {
                string hint = id == 15 ? "Windows 10 兼容模式" : Win10FrostHint;
                bool present = DescendantsOf<TextBlock>(body).Any(x => x.Text.Contains(hint));
                CompatibilityTests.Require(present == PlatformSupport.IsWindows10, "platform hint on page " + id);
            }
            if (id == 4)
            {
                var secondary = DescendantsOf<CheckBox>(body).Single(x => AutomationProperties.GetName(x) == "同步到副屏");
                CompatibilityTests.Require(secondary.IsChecked == true && p.BarAllScreens, "secondary taskbars default on");
                secondary.IsChecked = false;
                secondary.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                CompatibilityTests.Require(!p.BarAllScreens && p.Save() && !Prefs.Load().BarAllScreens && p.BarOn,
                    "secondary preference saved without changing primary");
                secondary.IsChecked = true;
                secondary.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                CompatibilityTests.Require(p.BarAllScreens && p.Save() && Prefs.Load().BarAllScreens, "restore secondary preference");
                var toggle = DescendantsOf<CheckBox>(body).SingleOrDefault(x => AutomationProperties.GetName(x) == "任务栏系统模糊");
                bool radius = DescendantsOf<TextBlock>(body).Any(x => x.Text == "模糊半径");
                CompatibilityTests.Require((toggle != null) == PlatformSupport.IsWindows10 &&
                    radius == PlatformSupport.IsWindows11, "taskbar controls");
                if (toggle != null)
                {
                    toggle.IsChecked = false;
                    toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    CompatibilityTests.Require(BarBlur == 0 && p.GlassBlur == 24, "disable Windows 10 blur independently");
                    toggle.IsChecked = true;
                    toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    CompatibilityTests.Require(BarBlur > 0 && p.GlassBlur == 24, "restore Windows 10 blur");
                }
                else CompatibilityTests.Require(BarBlur == 24, "preserve Windows 11 radius");
            }
            SavePreview(root, size, "page-" + id + suffix);
        }

        static void SavePreview(Visual view, Size size, string name, int scale = 1)
        {
            var bitmap = new RenderTargetBitmap((int)size.Width * scale, (int)size.Height * scale,
                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string path = PlatformSupport.Build + "-" + name + ".png";
            using (var output = File.Create(path)) encoder.Save(output);
        }

        void SetCheckSlider(string label, int value)
        {
            var slider = DescendantsOf<Slider>(body).Single(x => AutomationProperties.GetName(x) == label);
            slider.Value = value;
            CompatibilityTests.Require(slider.Value == value, label);
        }

        void CheckPeripheralSettings(Size size)
        {
            var headset=new PeripheralBattery("a","ROG DELTA II","headset",84,true,"ROG 2.4 GHz");
            var mouse=new PeripheralBattery("b","ROG OMNI RECEIVER","mouse",85,false,"ROG 2.4 GHz");
            var tablet=new PeripheralBattery("c","Wacom Intuos Pro M","tablet",-1,null,"USB");
            peripherals=new List<PeripheralBattery>{headset,mouse,tablet};
            peripheralUpdated=DateTime.Today.AddHours(12);
            CompatibilityTests.Require(BarBatteries().Count==3 && MiniBatteries().Count==3 &&
                IslandBatteries().Count==3 && p.IslandItems.Contains("peripherals"), "valid defaults");
            var readouts=BarReadings();
            CompatibilityTests.Require(readouts.Any(x=>x.Key=="耳机"&&x.Value.Contains("84%"))&&
                readouts.Any(x=>x.Key=="鼠标"&&x.Value=="85%")&&readouts.Any(x=>x.Key=="数位板"&&x.Value=="—"),"battery columns");
            var items=IslandReading.Available(p,islandPower,IslandBatteries());
            CompatibilityTests.Require(items.Count(x=>x.StartsWith("peripherals:"))==3,"one island slot per device");
            var wired=IslandReading.From("peripherals:c",current,islandPower,false,false,IslandBatteries());
            CompatibilityTests.Require(wired.Right=="—"&&wired.Unit==""&&wired.Small=="有线"&&tablet.Readout=="—","wired tablet dash");
            PageCheck(19,size);
            var onBar=DescendantsOf<CheckBox>(body).Single(x=>AutomationProperties.GetName(x)=="ROG DELTA II · 任务栏");
            onBar.IsChecked=false;
            onBar.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            CompatibilityTests.Require(!BarBatteries().Contains(headset)&&BarBatteries().Count==2&&MiniBatteries().Count==3&&
                IslandBatteries().Count==3,"independent per-device switches");
            CompatibilityTests.Require(p.Save() && Prefs.Load().PeripheralViews["a"]==5,"device switch saved");
            p.PeripheralViews.Clear();
            peripherals.Remove(tablet);
            CompatibilityTests.Require(BarBatteries().Count==2&&MiniBatteries().Count==2,"disconnect");
            peripherals.Add(tablet);
            PageCheck(5,size);
            PageCheck(4,size);
            PageCheck(12,size);
            PageCheck(10,size);
        }

        void ClickCheckButton(string name)
        {
            var button = DescendantsOf<Button>(body).Single(x => AutomationProperties.GetName(x) == name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        void CheckCompactMini(Size size)
        {
            var previous = p.MiniItems.ToArray();
            p.Bar = new List<string> { "ram" };
            p.PeripheralMini = false;
            current.Values["cpu"] = 2; current.Values["cpuTemp"] = 41;
            current.Values["gpu"] = 70; current.Values["gpuTemp"] = 37;
            current.Values["down"] = 78.9 * 1024; current.Values["up"] = 51.2 * 1024;
            current.Values["ram"] = 48; current.Values["busyDisk"] = 1;
            current.Info["busyDrive"] = "C:";
            // Re-enabling a metric appends it at the end. Reunite partners on
            // the band without mutating the list used by the vertical view.
            var shuffled = ShortReadings("gpuTemp ram up cpuTemp down gpu busyDisk cpu".Split(' ').ToList());
            var original = shuffled.ToArray();
            foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                var widths = new Dictionary<string, double>();
                var strip = new CompactMetrics(shuffled, true, 42, dpi, widths);
                CompatibilityTests.Require(shuffled.SequenceEqual(original) && strip.Count == 4 &&
                    new[] { "CPU|CPU温", "GPU|GPU温", "RAM|DISK", "↓|↑" }.All(widths.ContainsKey) &&
                    strip.Breaks(Mini.ArtWidth).Count - 1 == 1, "compact pairs at scale " + dpi);
                var single = ShortReadings(new List<string> { "cpuTemp" });
                single.Add(new KeyValuePair<string, string>("耳机", "84%"));
                CompatibilityTests.Require(new CompactMetrics(single, true, 42, dpi, widths).Count == 2,
                    "keep lone CPU temperature separate from peripherals");
            }
            if (PlatformSupport.IsWindows11)
            {
                var previousBar = p.Bar;
                p.Bar = Prefs.Defaults(true);
                PageCheck(4, new Size(1200, 987), "-screens");
                p.Bar = previousBar;
            }
            PageCheck(12, size, "-before");
            ClickCheckButton("横向数据条");
            CompatibilityTests.Require(p.MiniCompact && p.MiniItems.SequenceEqual(previous), "keep selected MINI metrics");
            OpenMetrics(12);
            PageCheck(3, size);
            ClickCheckButton("任务栏同款");
            CompatibilityTests.Require(p.Save(), "save compact layout");
            var saved = Prefs.Load();
            CompatibilityTests.Require(saved.MiniCompact && saved.MiniItems.SequenceEqual(Prefs.Defaults(true)) &&
                saved.Bar.SequenceEqual(new[] { "ram" }), "compact preset independent of taskbar");
            PageCheck(5, size, "-compact");
            PageCheck(12, size, "-compact");

            // Exercise the real, unshown widget. No shell window or live sensor is needed.
            mini = new Mini(delegate {}, delegate {}, delegate {}, delegate {}, p, history, artwork, Changed, logoInk);
            try
            {
                WidgetMaterial();
                UpdateMini();
                CheckMiniFrame("mini-compact", 1);
                p.PeripheralMini = true;
                UpdateMini();
                CheckMiniFrame("mini-peripherals", 2);
                // An unpaired RAM reading fits between CPU and GPU. Do not
                // move a peripheral into the gap or select a disk implicitly.
                p.MiniItems = "cpu cpuTemp ram gpu gpuTemp down up".Split(' ').ToList();
                UpdateMini();
                CheckMiniFrame("mini-seven", 2);
                // Disconnect and reconnect without changing the selected metrics.
                var devices = peripherals;
                peripherals = new List<PeripheralBattery>();
                UpdateMini();
                CheckMiniFrame("mini-disconnected", 1);
                peripherals = devices;
                UpdateMini();
                mini.CheckCompactRows(2);
                p.MiniItems = saved.MiniItems.Concat("freq logical cpuPower cpuFan vram ramUsed rx tx".Split(' ')).ToList();
                UpdateMini();
                var many = new CompactMetrics(CompactReadings(MiniBatteries()), true, 42, 1, new Dictionary<string,double>());
                int rows = many.Breaks(Mini.ArtWidth).Count - 1;
                CompatibilityTests.Require(rows >= 3, "multi-row fixture");
                CheckMiniFrame("mini-multiple", rows);
                mini.CheckSmallDesktop();
                p.MiniItems = saved.MiniItems.ToList();
                p.PeripheralMini = false;
                p.WidgetArt = false;
                WidgetMaterial();
                UpdateMini();
                CheckMiniFrame("mini-no-art", 1);
                p.MiniItems.Clear();
                UpdateMini();
                mini.CheckCompactRows(0);
                p.PeripheralMini = true;
                UpdateMini();
                mini.CheckCompactRows(1);
                p.MiniItems = saved.MiniItems.ToList();
                UpdateMini();
                ClickCheckButton("纵向曲线");
                CompatibilityTests.Require(!p.MiniCompact && mini.Height > Mini.ArtHeight + 46 &&
                    p.MiniItems.SequenceEqual(saved.MiniItems), "restore MINI curves without dropping metrics");
                p.MiniItems.Add("freq");
                UpdateMini();
                mini.CheckVerticalPages();
            }
            finally { mini.Close(); mini = null; }
        }

        void CheckMiniFrame(string name, int rows)
        {
            CompatibilityTests.Require(!mini.IsVisible && mini.Width == Mini.ArtWidth &&
                mini.Height == (p.WidgetArt ? Mini.ArtHeight : 36) + rows * 46, name + " dimensions");
            mini.CheckCompactRows(rows);
            var frame = (FrameworkElement)mini.Content;
            var size = new Size(mini.Width, mini.Height);
            frame.Measure(size);
            frame.Arrange(new Rect(size));
            frame.UpdateLayout();
            var strip = DescendantsOf<Mini.CompactBand>(frame).Single();
            var image = DescendantsOf<Image>(strip).Single();
            var readings = AutomationProperties.GetName(image);
            CompatibilityTests.Require(image.Source != null && readings.Contains("CPU温 41°C") &&
                readings.Contains("GPU 70%") && readings.Contains("↓ 78.9K/s") &&
                readings.Contains("DISK C: 1%") == p.MiniItems.Contains("busyDisk") &&
                readings.Contains("数位板 —") == MiniBatteries().Any(d => d.Wired), name + " compact metrics and wired tablet");
            CompatibilityTests.Require(rows == 1 || AutomationProperties.GetItemStatus(image) == "共 " + rows + " 行",
                name + " accessible row count");
            CompatibilityTests.Require(strip.ActualWidth > 0 && strip.ActualHeight == rows * 46 &&
                image.ActualHeight == rows * 46 && Math.Abs(image.Source.Height - rows * 46) < 1 &&
                Math.Abs(strip.TransformToAncestor(frame).Transform(new Point()).Y + strip.ActualHeight - size.Height) < 1,
                name + " strip below header");
            // Simulate the 14-DIP region normally applied by DesktopLayer to the HWND.
            frame.Clip = new RectangleGeometry(new Rect(size), 14, 14);
            SavePreview(frame, size, name, 2);
            frame.Clip = null;
        }

        const string FirstNote = "周五 19:30 和朋友联机", SecondNote = "明日行程\r\n09:30  图书馆还书\r\n12:00  午饭，记得带伞\r\n15:00  取快递\r\n18:30  散步\r\n出门记得带耳机和充电器";

        void CheckNoteEditor()
        {
            var owner = new Mini(delegate {}, delegate {}, delegate {}, delegate {}, p, history, artwork, Changed, logoInk);
            var editor = owner.NoteEditorForTest();
            try
            {
                var frame = (FrameworkElement)editor.Content;
                var size = new Size(editor.Width, editor.Height);
                frame.Measure(size);
                frame.Arrange(new Rect(size));
                frame.UpdateLayout();
                var entry = DescendantsOf<TextBox>(frame).Single(x => AutomationProperties.GetName(x) == "便笺内容");
                var picker = DescendantsOf<ComboBox>(frame).Single(x => AutomationProperties.GetName(x) == "选择便笺");
                Action<string> click = name => DescendantsOf<Button>(frame).Single(x => AutomationProperties.GetName(x) == name)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CompatibilityTests.Require(!editor.IsVisible && !owner.IsVisible && entry.Text == "", "unshown note editor");
                entry.Text = "周五联机";
                click("新增便笺");
                CompatibilityTests.Require(entry.Text == "" && p.Notes.Count == 2 && picker.SelectedIndex == 1, "create note");
                entry.Text = SecondNote;
                click("上一条便笺");
                CompatibilityTests.Require(entry.Text == "周五联机" && p.NoteIndex == 0 && !entry.CanUndo,
                    "previous note in editor with separate undo history");
                entry.Text = FirstNote;
                click("下一条便笺");
                CompatibilityTests.Require(entry.Text == SecondNote && picker.SelectedIndex == 1, "next note in editor");
                picker.SelectedIndex = 0;
                CompatibilityTests.Require(entry.Text == FirstNote && p.CurrentNote == FirstNote &&
                    p.Notes.SequenceEqual(new[] { FirstNote, SecondNote }), "pick an edited note without losing changes");
                frame.Measure(size);
                frame.Arrange(new Rect(size));
                frame.UpdateLayout();
                SavePreview(frame, size, "note-editor", 2);
                click("新增便笺");
                entry.Text = "删除确认测试";
                owner.NoteDeletionForTest(false);
                CompatibilityTests.Require(p.Notes.Count == 3 && entry.Text == "删除确认测试", "cancel note deletion");
                owner.NoteDeletionForTest(true);
                CompatibilityTests.Require(p.Notes.Count == 2 && entry.Text == SecondNote && picker.SelectedIndex == 1,
                    "confirmed deletion restores previous entry");
                picker.SelectedIndex = 0;
            }
            finally { editor.Close(); owner.Close(); }
        }

        int CheckTile(Mini.ExtraTiles tile, Mini.TileKind kind, bool show, int mask)
        {
            tile.Configure(MiniPaper());
            int h = Mini.ExtraTiles.BlockHeight(p, kind);
            tile.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            CompatibilityTests.Require((h > 0) == show && tile.DesiredSize.Height == h &&
                (tile.Visibility == Visibility.Visible) == show, kind + " visibility and height " + mask);
            if (show)
            {
                var size = new Size(Mini.ExtraTiles.TileWidth, h);
                tile.Arrange(new Rect(size));
                tile.UpdateLayout();
                CompatibilityTests.Require(tile.DesiredSize.Width == size.Width && tile.RenderSize == size,
                    kind + " dimensions " + mask);
            }
            return h;
        }

        void CheckExtraTiles(Size viewport)
        {
            p.MiniCompact = p.WidgetArt = true;
            p.PeripheralMini = true;
            p.MiniItems = Prefs.Defaults(true);
            p.WidgetTransparency = 46;
            p.WidgetBlur = 78;
            var tiles = new Mini.ExtraTiles(p, null);
            var weather = new Mini.ExtraTiles(p, null, Mini.TileKind.Weather);
            var notes = new Mini.ExtraTiles(p, null, Mini.TileKind.Notes);
            for (int mask = 0; mask < 16; mask++)
            {
                p.MiniClock = (mask & 1) != 0;
                p.MiniDate = (mask & 2) != 0;
                p.MiniWeather = (mask & 4) != 0;
                p.MiniNote = (mask & 8) != 0;
                int clock = CheckTile(weather, Mini.TileKind.Weather, (mask & 7) != 0, mask);
                int note = CheckTile(notes, Mini.TileKind.Notes, p.MiniNote, mask);
                int h = CheckTile(tiles, Mini.TileKind.Combined, mask != 0, mask);
                int gap = clock > 0 && note > 0 ? 10 : 0;
                CompatibilityTests.Require(h == clock + note + gap, "gap only between visible cards " + mask);
                if (note > 0)
                {
                    var sheet = (FrameworkElement)tiles.Children[1];
                    CompatibilityTests.Require(sheet.TransformToAncestor(tiles).Transform(new Point()).Y == clock + gap &&
                        sheet.ActualHeight == note, "no overlap or leftover weather space " + mask);
                }
            }

            CheckNoteEditor();
            var full = new Size(Mini.ExtraTiles.TileWidth, Mini.ExtraTiles.BlockHeight(p));
            tiles.Clip = new RectangleGeometry(new Rect(full), 14, 14);
            string city = Weather.City, report = Weather.ShortText, tip = Weather.Tooltip;
            try
            {
                // Only inject display strings. Never start location or weather requests.
                Action<string,string,string> capture = (name, place, summary) => {
                    Weather.City = place;
                    Weather.ShortText = summary;
                    Weather.Tooltip = place.Length == 0 ? "" : place + "  " + summary + "\n示例天气";
                    tiles.Refresh();
                    tiles.Measure(full);
                    tiles.Arrange(new Rect(full));
                    tiles.UpdateLayout();
                    var text = DescendantsOf<TextBlock>(tiles).Select(x => x.Text).ToList();
                    CompatibilityTests.Require(text.Contains(FirstNote) == (p.CurrentNote == FirstNote) &&
                        text.Contains(SecondNote) == (p.CurrentNote == SecondNote), "card follows note selection " + name);
                    SavePreview(tiles, full, "cards-" + name, 2);
                };
                capture("sunny", "武陵", "晴 23°C");
                p.MoveNote(1);
                capture("cloudy", "四号谷地", "多云 16°C");
                foreach (var tile in new[] { weather, notes })
                {
                    tile.Refresh();
                    tile.UpdateLayout();
                    SavePreview(tile, tile.RenderSize, tile == weather ? "card-weather" : "card-notes", 2);
                }
                var screen = PlatformSupport.IsWindows10 ? viewport : new Size(1200, 880);
                PageCheck(12, screen, "-cards");
                if (!PlatformSupport.IsWindows10 && body.ScrollableHeight > 0)
                    PageCheck(12, new Size(screen.Width, screen.Height + Math.Ceiling(body.ScrollableHeight) + 4), "-cards");
                var band = DescendantsOf<Mini.CompactBand>(body).Single();
                CompatibilityTests.Require(band.ActualHeight == 2 * Mini.CompactBand.BandHeight &&
                    DescendantsOf<TextBlock>(body).Any(t => t.Text == SecondNote) &&
                    DescendantsOf<TextBlock>(body).Any(t => t.Text == Weather.City), "complete two-row desktop preview");
                // Only invoke card resets. Resetting MINI itself would show a window.
                CompatibilityTests.Require(DescendantsOf<Button>(body).Any(b => AutomationProperties.GetName(b) == "重置 MINI 位置"),
                    "independent MINI reset button");
                p.WidgetX = 280; p.WidgetY = 60;
                p.WeatherX = -495; p.WeatherY = 50;
                p.NoteX = 524; p.NoteY = -164;
                var desktop = DesktopLayout.Current();
                CompatibilityTests.Require(desktop != null, "detect current desktop for position reset");
                p.DesktopLayouts[desktop.Key] = new int?[] { 60, 90, 530, 100, 540, 350 };
                ClickCheckButton("重置天气卡片位置");
                CompatibilityTests.Require(desktop.Read(p).SequenceEqual(new int?[] { 60, 90, null, null, 540, 350 }) &&
                    mini == null, "reset only weather on the active desktop without showing MINI");
                ClickCheckButton("重置便笺位置");
                CompatibilityTests.Require(desktop.Read(p).SequenceEqual(new int?[] { 60, 90, null, null, null, null }) &&
                    p.WeatherX == -495 && p.WeatherY == 50 && p.NoteX == 524 && p.NoteY == -164 &&
                    p.WidgetX == 280 && p.WidgetY == 60 && mini == null, "reset notes without changing legacy anchors");
                capture("long-city", "四号谷地联合工业园区北部气象观测站", "晴间多云 -12°C");
                capture("rain", "武陵", "雷雨 18°C");
                capture("no-weather", "", "");
                p.DeleteNote();
                p.DeleteNote();
                capture("no-notes", "武陵", "晴 23°C");
            }
            finally { Weather.City = city; Weather.ShortText = report; Weather.Tooltip = tip; }
        }

        internal void CheckSettings()
        {
            catalog = new List<StartApp>();
            lastScan = DateTime.MaxValue;
            p.AutoArtwork = p.AutoAvatars = p.LiveGlass = p.TerminalPortrait = false;
            p.Rank = false;
            p.GlassBlur = 24;
            p.IslandOn = false; // Render the preview without creating a top-level island.
            islandKey = "cpu";
            PaintAvatar();
            atlas = TerminalAtlas.Create();
            var size = new Size(1050, 740);
            foreach (int id in new[] { 0, 5, 4, 8, 9, 10, 13, 15, 12 }) PageCheck(id, size);
            SetCheckSlider("透明度", 74);
            SetCheckSlider("磨砂程度", 50);
            PageCheck(16, size);
            SetCheckSlider("菜单背景透明度", 60);
            SetCheckSlider("菜单磨砂程度", 51);
            CompatibilityTests.Require(p.Save(), "save isolated preferences");
            var saved = Prefs.Load();
            CompatibilityTests.Require(saved.TerminalBlur == 51 && saved.TerminalTransparency == 60 &&
                saved.WidgetBlur == 50 && saved.WidgetTransparency == 74 && !saved.LiveGlass &&
                saved.GlassBlur == 24 && saved.Win10TaskbarBlur == (PlatformSupport.IsWindows10 ? (bool?)true : null), "independent glass settings");
            var viewport = PlatformSupport.IsWindows10 ? new Size(895,645) : size;
            CheckPeripheralSettings(viewport);
            CheckCompactMini(viewport);
            CheckExtraTiles(viewport);
            CheckTerminal();
            Console.WriteLine("PASS   build {0}: 12 WPF pages, both MINI layouts, battery routing, 16 tile layouts, notes and settings round trip", PlatformSupport.Build);
        }

        void CheckTerminal()
        {
            p.TerminalTransparency = 0;
            p.TerminalPieces = 10;
            current.Values["cpu"] = 17; current.Values["gpu"] = 38; current.Values["ram"] = 49;
            current.Values["uptime"] = 17640; current.Values["cpuPower"] = 65;
            current.Values["down"] = 3820000; current.Values["up"] = 762000;
            p.MenuPins = Prefs.DefaultPins();
            var sheet = new Terminal(this, false);
            try { sheet.ValidateScene(); }
            finally { sheet.Close(); }
            CompatibilityTests.Require(terminal == null, "release the terminal scene");
        }

        internal sealed partial class Terminal
        {
            void CaptureScene(string suffix)
            {
                var size = new Size(W, D);
                canvas.Measure(size); canvas.Arrange(new Rect(size)); canvas.UpdateLayout();
                SavePreview(canvas, size, "terminal-" + suffix, suffix == "orbit" ? 2 : 1);
            }
            static readonly Pen seamProbe = new Pen(Brushes.Black, .3);
            void CheckSeams(ArcCard card, int column, double top)
            {
                bool right = column != 0;
                var track = projection.Column(column);
                double h = card.key.Height;
                var anchor = card.surface.TranslatePoint(new Point(), mapArt);
                var center = new Point(track.Middle(top + h / 2), top + h / 2);
                var hit = VisualTreeHelper.HitTest(home, mapArt.TranslatePoint(center, home));
                CompatibilityTests.Require(hit != null && card.key.IsAncestorOf(hit.VisualHit), "arc key hit area");
                foreach (bool rear in new[] { false, true })
                {
                    var curve = rear ? card.surface.back : card.surface.outline;
                    var band = projection.Column(column, rear);
                    foreach (double fraction in new[] { .16, .5, .84 })
                    {
                        double y = top + fraction * h + (rear ? 6 : 0);
                        foreach (double x in new[] { band.L(y), band.R(y) })
                        {
                            var sample = new Point(x - anchor.X, y - anchor.Y);
                            CompatibilityTests.Require(x > 0 && x < W && curve.StrokeContains(seamProbe, sample, .01,
                                ToleranceType.Absolute), "projected card seam column " + column + " at " + sample);
                        }
                        double edge = projection.Circle(Rim).X(y, right);
                        CompatibilityTests.Require(right ? band.L(y) > edge : band.R(y) < edge, "card clears bezel");
                    }
                }
            }
            void CheckProjection()
            {
                var scene = mapArt.Children.OfType<Viewport3D>().Single();
                var model = (ModelVisual3D)scene.Children[0];
                foreach (var aimPoint in new[] { new Vector(), new Vector(1, 1), new Vector(-1, 1),
                    new Vector(-1, -1), new Vector(1, -1) })
                {
                    offset = aimPoint;
                    Project();
                    foreach (double position in new[] { 0, 1.5, 4 })
                    {
                        SetRail(position);
                        canvas.UpdateLayout();
                        // Independent check against WPF's actual camera/viewport, including
                        // the mesh transform and the raised white conductor contacts.
                        var camera = model.TransformToAncestor(mapArt);
                        foreach (var r in new[] { Rim, LightRadius, KeyRadius + 3, DockRadius })
                        {
                            double z = r == LightRadius ? LightZ : 0;
                            var ring = projection.Circle(r, z);
                            for (int degrees = 0; degrees < 360; degrees += 10)
                            {
                                var p = RingPoint(degrees, r);
                                var q = camera.Transform(model.Content.Transform.Transform(new Point3D(p.X, -p.Y, z)));
                                double dx = q.X - ring.cx, dy = q.Y - ring.cy;
                                double error = Math.Abs(ring.xx * dx * dx + 2 * ring.xy * dx * dy + ring.yy * dy * dy - 1);
                                CompatibilityTests.Require(error < 1e-6, "WPF projection mismatch " + error);
                            }
                        }
                        for (int i = 0; i < portCards.Length; i++) CheckSeams(portCards[i], 0, PortY(i));
                        for (int i = 0; i < railRows.Count; i++)
                        {
                            double top = RailY(i - position);
                            if (top + TileH * .5 < RailTop || top + TileH * .5 > RailTop + RailHeight) continue;
                            CheckSeams(railRows[i].first, 1, top);
                            CheckSeams(railRows[i].second, 2, top);
                        }
                        for (int i = 0; i < 2; i++)
                        {
                            foreach (double d in new[] { 18d, 60, 100, 145 })
                            {
                                double x = HubX + (i == 0 ? -d : d);
                                var pt = new Point(x, projection.Circle(DockRadius).Bottom(x));
                                var local = mapArt.TranslatePoint(pt, dockPlate[i]);
                                CompatibilityTests.Require(dockPlate[i].Data.StrokeContains(seamProbe, local, .01,
                                    ToleranceType.Absolute), "lower button follows the projected inner rim");
                            }
                        }
                    }
                    if (aimPoint.X == -1 && aimPoint.Y == 1) CaptureScene("tilted");
                }
                RestCamera();
                SetRail(0);
                Console.WriteLine("PASS   orbit seams and hit areas, 5 camera positions and 3 scroll offsets");
            }
            internal void ValidateScene()
            {
                CompatibilityTests.Require(host.test && !IsVisible && !Motion && orbit &&
                    chart != null && railRows.Count == 9 && !timer.IsEnabled, "isolated terminal scene");
                CaptureScene("orbit");
                CheckProjection();
                for (int n = 5; n <= 10; n++)
                {
                    var sites = OrbitSites(n);
                    host.p.TerminalPieces = n;
                    DrawPieces();
                    CompatibilityTests.Require(sites.Length == n && pieces.Children.Count == n + 1, "application count");
                    for (int i = 0; i < n; i++)
                    {
                        var hit = new Rect(sites[i].X - 46, sites[i].Y - 59, 92, 83);
                        CompatibilityTests.Require(hit.Top >= 106 && hit.Bottom < 418 && hit.Left > 300 && hit.Right < 756 &&
                            !sites.Take(i).Any(x => hit.IntersectsWith(new Rect(x.X - 46, x.Y - 59, 92, 83))), "orbit pin clearance");
                    }
                }
                ScrollRail(99); SelectCover(1, false);
                CompatibilityTests.Require(railPosition == 4 && coverIndex == 1 && !railTimer.IsEnabled, "shortcut rail end");
                CaptureScene("scroll");
                EditPins();
                CompatibilityTests.Require(LastRow == 0 && editing && !pieces.IsHitTestVisible && !pieces.IsEnabled, "ten editable pins");
                CaptureScene("edit");
                Browse(2);
                search.Text = "calc";
                CompatibilityTests.Require(results.Count > 0 && results[0].Id == "calc" && drawer.Visibility == Visibility.Visible, "search shortcuts");
                CaptureScene("search");
                ChangePin(results[0]);
                CompatibilityTests.Require(pieces.IsEnabled && AutomationProperties.GetName(pieces.Children[2]) == "地图应用 计算器",
                    "changing a shortcut immediately refreshes the map");
                CompatibilityTests.Require(host.p.MenuPins[2] == "calc" && host.p.MenuPins[5] == "docs" &&
                    !editing && slot == -1 && search.Text == "", "swap shortcut slots");
                ShowPower(); CaptureScene("power"); HideFlyout(false);
                ShowAccount(); CaptureScene("account"); HideFlyout(false);
                foreach (bool next in new[] { false, true })
                {
                    StopScene(); host.ReleaseMenu(this);
                    host.p.TerminalOrbit = next;
                    Resume();
                    CompatibilityTests.Require(orbit == next && host.p.MenuPins[2] == "calc" && !trackingCamera &&
                        drawer.Visibility != Visibility.Visible && home.Visibility == Visibility.Visible, "switch scene without replacing window");
                    CaptureScene(next ? "restored" : "classic");
                }
                host.p.TerminalMotion = false;
                CompatibilityTests.Require(host.p.Save() && !Prefs.Load().TerminalMotion && Prefs.Load().TerminalOrbit,
                    "persist terminal motion and style");
                Console.WriteLine("PASS   3D terminal, 5-10 pins, carousel, edit/search, flyouts, classic and restored scenes");
            }
        }
    }

    internal sealed partial class Mini
    {
        internal Window NoteEditorForTest() { return BuildNoteEditor(); }
        internal void NoteDeletionForTest(bool accept) { ConfirmNoteDeletion(i=>accept); }

        internal void CheckCompactRows(int expected)
        {
            CompatibilityTests.Require(pages == 1 && page == 0 && !timer.IsEnabled &&
                pager.Visibility == Visibility.Collapsed && table.Visibility == Visibility.Collapsed,
                "horizontal MINI never paginates");
            if (expected == 0)
            {
                CompatibilityTests.Require(empty.Visibility == Visibility.Visible && band.Visibility == Visibility.Collapsed,
                    "show the metric chooser when MINI has no data");
                return;
            }
            CompatibilityTests.Require(band.Visibility == Visibility.Visible && band.Height == expected * 46 &&
                Height == HeaderSize + expected * 46, "compact band row count " + expected);
        }

        internal void CheckSmallDesktop()
        {
            workHeight = HeaderSize + CompactBand.BandHeight * 2;
            LayoutRows();
            var frame = (FrameworkElement)Content;
            var size = new Size(Width, Height);
            frame.Measure(size);
            frame.Arrange(new Rect(size));
            frame.UpdateLayout();
            CompatibilityTests.Require(Height == workHeight && bandHost.ScrollableHeight > 0 &&
                pages == 1 && !timer.IsEnabled, "continuous overflow on short desktop");
            workHeight = int.MaxValue;
            LayoutRows();
            CompatibilityTests.Require(Height == HeaderSize + band.Height, "restore full desktop height");
        }

        internal void CheckVerticalPages()
        {
            CompatibilityTests.Require(pages > 1 && page == 0 && pager.Visibility == Visibility.Visible &&
                table.Visibility == Visibility.Visible && band.Visibility == Visibility.Collapsed,
                "preserve vertical pagination");
            Step(1);
            CompatibilityTests.Require(page == 1, "advance vertical layout");
        }
    }

    internal sealed partial class TaskbarGroup
    {
        internal static void CheckDisplays()
        {
            using (var group = new TaskbarGroup())
            {
                // Test discovery changes without touching Explorer, any real
                // taskbar window or the Windows material service.
                group.settings = new Prefs { BarOn = false, Style = 0, Liquid = true, LiquidBar = true };
                var a = new IntPtr(1);
                var b = new IntPtr(2);
                var c = new IntPtr(3);
                var values = new List<KeyValuePair<string, string>> {
                    new KeyValuePair<string, string>("CPU","42%"), new KeyValuePair<string, string>("CPU温","61°C"),
                    new KeyValuePair<string, string>("GPU","36%"), new KeyValuePair<string, string>("GPU温","58°C")
                };
                group.Apply(group.primary);
                group.Update(values);
                group.Reconcile(new List<IntPtr> { a, b });
                var previous = group.others[a];
                group.Reconcile(new List<IntPtr> { a, c });
                CompatibilityTests.Require(group.others.Count == 2 && group.others[a] == previous &&
                    !group.others.ContainsKey(b) && group.others.ContainsKey(c), "replace one taskbar after hot-plug");
                Taskbar.CheckDisplays(group.primary, previous);
                group.settings.BarAllScreens = false;
                group.Configure(group.settings, 24, null, null);
                CompatibilityTests.Require(group.others.Count == 0 && !group.watch.IsEnabled, "disable only secondary taskbars");
            }
        }
    }

    internal sealed partial class Taskbar
    {
        internal static void CheckDisplays(Taskbar main, Taskbar other)
        {
            var primary = new Rectangle { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
            var secondaryScreen = new Rectangle { Left = -2560, Top = -360, Right = 0, Bottom = 1080 };
            var foreground = secondaryScreen;
            CompatibilityTests.Require(foreground.Covers(secondaryScreen) && !foreground.Covers(primary),
                "secondary fullscreen leaves the primary visible");
            foreground.Bottom -= 60;
            CompatibilityTests.Require(!foreground.Covers(secondaryScreen), "maximized window excludes taskbar");
            CompatibilityTests.Require(main.items.Count == 4 && main.items.SequenceEqual(other.items) &&
                other.onLaunch == null && main.liquid != null && other.liquid != null && main.liquid != other.liquid,
                "shared readings, independent taskbar optics and primary launcher only");
            main.DrawFixture(0, 1032, 1920, 1, 0, 840);
            var original = main.livePlate;
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                other.DrawFixture(-2560, -200, 2560, scale, 320, 850);
                CompatibilityTests.Require(other.livePlate != original && main.livePlate == original,
                    "secondary geometry cannot change primary strip");
            }
        }

        void DrawFixture(int left, int top, int width, double scale, int occupiedStart, int occupiedEnd)
        {
            taskRect = new Rectangle { Left = left, Top = top, Right = left + width, Bottom = top + (int)(48 * scale) };
            dpi = scale;
            style = 6;
            texture = 76;
            opacity = 48;
            twoRows = true;
            var taken = new List<Space> { new Space(occupiedStart, occupiedEnd) };
            var gaps = FreeSpaces(taken, width / scale, secondary != IntPtr.Zero);
            string state;
            var launcherBox = TaskbarLauncher.Allocate(gaps, new System.Drawing.Rectangle(left, top, width, taskRect.Height),
                scale, false, true, 0, null, null, out spaces, out state);
            drawing = new DrawingVisual();
            Draw(0, true, scale);
            CompatibilityTests.Require(launcherBox.IsEmpty && !livePlate.IsEmpty && drawing.Drawing.Bounds.Width > 0 &&
                spaces.Any(s => livePlate.Left >= s.Left - 0.5 && livePlate.Right <= s.Right + 0.5) &&
                (livePlate.Right < occupiedStart || livePlate.Left > occupiedEnd) &&
                (secondary == IntPtr.Zero || (livePlate.Left >= 52 && livePlate.Right <= width / scale - 108)),
                "local coordinates, icon and clock exclusion, data and liquid backdrop");
            Draw(0, false, scale);
            CompatibilityTests.Require(livePlate.IsEmpty && drawing.Drawing.Bounds.Width > 0,
                "contours and glass remain when data has no room");
            Draw(0, true, scale);
        }
    }

    internal static class CompatibilityTests
    {
        internal static void Require(bool value, string check)
        {
            if (!value) throw new Exception("Failed: " + check + " on " + PlatformSupport.Build);
        }

        static void CheckClassicBar()
        {
            PlatformSupport.SimulatedBuild = 19045;
            foreach (var path in new[] { "WorkerW/MSTaskListWClass", "WorkerW/MSTaskSwWClass/MSTaskListWClass",
                                         "MSTaskListWClass", "ReBarWindow32/MSTaskSwWClass/MSTaskListWClass" })
            {
                var parts = path.Split('/');
                Func<IntPtr,string,IntPtr> child = (parent, name) => {
                    int n = parent.ToInt32() - 1;
                    return n >= 0 && n < parts.Length && parts[n] == name ? new IntPtr(n + 2) : IntPtr.Zero;
                };
                IntPtr host;
                Require(Win10Taskbar.FindList(new IntPtr(1), true, child, out host) == new IntPtr(parts.Length + 1) &&
                    host == new IntPtr(parts.Length), "secondary classic layout " + path);
                if (parts[0] == "WorkerW")
                    Require(Win10Taskbar.FindList(new IntPtr(1), false, child, out host) == IntPtr.Zero,
                        "primary classic layout remains strict");
            }
            var band = new Space(300, 1600);
            var apps = new List<Space> { new Space(400, 450), new Space(300, 350) };
            var right = Win10Taskbar.FreeSpace(band, apps).Single();
            Require(right.Left == 458 && right.Right == 1592, "classic app band margins");
            Require(Win10Taskbar.FreeSpace(band, new List<Space>()).Count == 0, "unreadable buttons");
            Require(Win10Taskbar.FreeSpace(new Space(300, 480), apps).Count == 0, "overflow");
            Require(Win10Taskbar.FreeSpace(band, new List<Space> { new Space(1800, 1900) }).Count == 0,
                "ignore buttons on other screens");
            apps.Add(new Space(1100, 1780));
            Require(Win10Taskbar.FreeSpace(band, apps).Count == 0, "avoid gaps within rows");
            foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                var box = new Space(250 / dpi, 1500 / dpi);
                var middle = new List<Space> { new Space(550 / dpi, 1000 / dpi) };
                var result = Win10Taskbar.FreeSpace(box, middle);
                Require(result.Count == 2 && result[0].Left == box.Left + 8 &&
                    result[0].Right == middle[0].Left - 8 && result[1].Left == middle[0].Right + 8 &&
                    result[1].Right == box.Right - 8, "centered icons at scale " + dpi);
                var tray = new System.Drawing.Rectangle(-1920, 200, 1920, (int)Math.Round(30 * dpi));
                List<Space> remaining;
                string status;
                // Feed DIP bounds measured from this tray, not the unscaled 1600-DIP fixture above.
                var slot = result[1];
                var button = TaskbarLauncher.Allocate(new List<Space> { slot }, tray, dpi, true, true, 0,
                    new Space(0, 48), new Space(48, 240), out remaining, out status);
                Require(!button.IsEmpty && tray.Contains(button) && button.Left >= tray.Left + slot.Left * dpi - .0001 &&
                    remaining.Any(x => tray.Left + x.Left * dpi > button.Right), "small taskbar, secondary origin " + dpi);
                var stale = TaskbarLauncher.Allocate(new List<Space> { new Space(1400 / dpi, 2200 / dpi) },
                    tray, dpi, true, true, 0, null, null, out remaining, out status);
                Require(stale.IsEmpty, "reject stale geometry outside monitor");
            }
            Require(Win10Taskbar.AccentState(0) == 2 && Win10Taskbar.AccentState(1) == 3 &&
                Win10Taskbar.AccentState(60) == 3, "classic blur switch");
            Require(ShellGlass.Tint(0, 1, false) == 0xfff6f7f5u &&
                ShellGlass.Tint(100, 2, true) == 0x0024201du, "light and dark tint");
            for (int t = 0; t <= 100; t++)
            {
                uint theme = ShellGlass.Tint(t, 0, true);
                Require((theme >> 24) == (uint)Math.Round(255 * (100 - t) / 100d), "tint opacity " + t);
                Require(theme == ShellGlass.Tint(t, 1, false) &&
                    ShellGlass.Tint(t, 0, false) == ShellGlass.Tint(t, 2, true), "system theme");
            }
            PlatformSupport.SimulatedBuild = null;
            Console.WriteLine("PASS   classic taskbar geometry, overflow, missing UIA, blur, tint and opacity");
        }

        static void CheckTilePositions()
        {
            // A legacy MINI position is in DIPs. Each new card has its own
            // physical-pixel anchor and may live on a different monitor.
            File.WriteAllText(Prefs.FilePath, @"{""WidgetX"":-412.5,""WidgetY"":72.5}");
            var p = Prefs.Load();
            Require(p.BarAllScreens, "legacy installations enable multi-display taskbars");
            Require(p.WidgetX == -412.5 && p.WidgetY == 72.5 && p.WeatherX == null && p.WeatherY == null &&
                p.NoteX == null && p.NoteY == null, "legacy profile has no card anchors");
            p.WeatherX = -1720; p.WeatherY = 240;
            p.NoteX = 492; p.NoteY = -975;
            p.MiniCompact = true;
            Require(p.Save(), "save independent card anchors");
            p = Prefs.Load();
            Require(p.WeatherX == -1720 && p.WeatherY == 240 && p.NoteX == 492 && p.NoteY == -975 &&
                p.WidgetX == -412.5 && p.WidgetY == 72.5 && p.MiniCompact, "independent monitor coordinates");
            p.WeatherX = p.WeatherY = null;
            p.MiniCompact = p.MiniNote = false;
            Require(p.Save(), "save after resetting only the weather card");
            p = Prefs.Load();
            Require(p.WeatherX == null && p.WeatherY == null && p.NoteX == 492 && p.NoteY == -975 &&
                p.WidgetX == -412.5 && !p.MiniCompact && !p.MiniNote, "hidden notes retain position across layout changes");
            p.NoteX = p.NoteY = null;
            p.MiniNote = true;
            Require(p.Save(), "save cleared anchors");
            p = Prefs.Load();
            Require(p.NoteX == null && p.NoteY == null && p.WidgetY == 72.5, "clear note anchor independently");

            var left = new Rect(-1920, -120, 1920, 1040);
            var above = new Rect(180, -1440, 2560, 1440);
            var small = new Rect(-191, 20, 151, 93);
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                foreach (var kind in new[] { Mini.TileKind.Weather, Mini.TileKind.Notes })
                {
                    int h = Mini.ExtraTiles.BlockHeight(p, kind);
                    var placed = Mini.FitTile(left, new Point(-1720, 240), h, scale);
                    Require(placed.Left == -1720 && placed.Top == 240 && placed.Width == 264 * scale &&
                        Math.Abs(placed.Height - h * scale) < 1, "preserve negative X at " + scale);
                    var top = Mini.FitTile(above, new Point(-9999, -9999), h, scale);
                    var bottom = Mini.FitTile(above, new Point(9999, 9999), h, scale);
                    Require(above.Contains(top) && above.Contains(bottom) && top.TopLeft == above.TopLeft &&
                        bottom.BottomRight == above.BottomRight, "clamp card within upper monitor " + scale);
                    var fit = Mini.FitTile(small, small.TopLeft, h, scale);
                    double factor = Math.Min(small.Width / 264, small.Height / h);
                    Require(!fit.IsEmpty && small.Contains(fit) && Math.Abs(fit.Width - 264 * factor) < 1 &&
                        Math.Abs(fit.Height - h * factor) < 1, "shrink tile proportionally on small desktop " + scale);
                }
                var monitor = new Rect(left.Left, left.Top, Mini.ArtWidth * scale, (Mini.ArtHeight + 92) * scale);
                var unplaced = Mini.ExtrasBounds(left, monitor, Mini.ExtraTiles.BlockHeight(p), scale);
                Require(!unplaced.IsEmpty && left.Contains(unplaced) && !unplaced.IntersectsWith(monitor),
                    "unplaced cards beside compact MINI " + scale);
                var existing = Mini.FitTile(left, unplaced.TopLeft, 216, scale);
                var desired = Mini.FitTile(left, unplaced.TopLeft, 142, scale);
                var adjusted = DesktopPacking.Arrange(left, new[] { monitor, desired, existing }, 1, scale);
                CheckPlacement(adjusted, left);
                Require(adjusted[0] == monitor && adjusted[2] == existing && adjusted[1].Size == desired.Size,
                    "enable weather after note " + scale);
                Require(DesktopPacking.Arrange(left, adjusted, 1, scale).SequenceEqual(adjusted),
                    "preserve unobstructed reset target " + scale);
            }
        }

        static void CheckPlacement(Rect[] windows, params Rect[] work)
        {
            Require(windows.Length == 3, "all three desktop slots");
            for (int i = 0; i < windows.Length; i++)
            {
                var r = windows[i];
                Require(r.Width >= 1 && r.Height >= 1 && work.Any(a => a.Contains(r)),
                    "desktop window " + i + " must be visible on one screen: " + r);
                for (int j = 0; j < i; j++)
                {
                    var intersection = Rect.Intersect(r, windows[j]);
                    Require(intersection.IsEmpty || intersection.Width == 0 || intersection.Height == 0,
                        "desktop windows overlap: " + r + " and " + windows[j]);
                }
            }
        }

        // Simulate showing a desktop or dropping one window without changing
        // the host's resolution or creating any visible HWNDs.
        static Rect[] PlaceDesktop(DesktopLayout layout, Prefs p, int height, int moved = -1, Rect? drop = null)
        {
            var anchors = layout.Read(p);
            if (drop.HasValue) layout.Drop(anchors, moved, drop.Value);
            var windows = layout.Arrange(p, anchors, height, moved);
            layout.Remember(p, anchors, windows, moved);
            return windows;
        }

        static void CheckDesktopLayouts()
        {
            var main = new DesktopLayout.Display(new Rect(0, 0, 1920, 1080), new Rect(0, 0, 1920, 1032), 96);
            var left = new DesktopLayout.Display(new Rect(-2560, -360, 2560, 1440), new Rect(-2560, -360, 2560, 1380), 120);
            var hd = new DesktopLayout(main);
            var uhd = new DesktopLayout(new DesktopLayout.Display(new Rect(0, 0, 3840, 2160), new Rect(0, 0, 3840, 2088), 144));
            var dual = new DesktopLayout(main, left);
            var reordered = new DesktopLayout(left, main);
            var taskbar = new DesktopLayout(new DesktopLayout.Display(main.Bounds, new Rect(150, 0, 1770, 1080), 96));
            Require(hd.Key == taskbar.Key && dual.Key == reordered.Key && dual.Key != hd.Key &&
                hd.Key != new DesktopLayout(new DesktopLayout.Display(main.Bounds, main.Work, 120)).Key &&
                dual.Key != new DesktopLayout(main, new DesktopLayout.Display(new Rect(1920, 0, 2560, 1440),
                    new Rect(1920, 0, 2560, 1380), 120)).Key, "stable keys distinguish scale and monitor arrangement");

            // The first run after upgrading can be on a smaller remote desktop.
            // The original 4K anchors must still be usable after reconnecting.
            var p = new Prefs { WidgetX = 2160, WidgetY = 8, WeatherX = 2829, WeatherY = 12, NoteX = 2829, NoteY = 240 };
            CheckPlacement(PlaceDesktop(hd, p, 396), main.Work);
            var clamped = hd.Arrange(p, new int?[] { 1890, 8, 1896, 12, 1896, 240 }, 396, -1);
            CheckPlacement(clamped, main.Work);
            Require(clamped[0] == new Rect(1602, 8, 318, 396) && clamped[1].Width == 264 && clamped[2].Width == 264,
                "clamping three windows to the same edge must not shrink them if space is available");
            var single = PlaceDesktop(hd, p, 396, 0, new Rect(110, 40, 318, 396));
            Require(single[0].TopLeft == new Point(110, 40), "manual move on 1080p");
            var large = PlaceDesktop(uhd, p, 396);
            Require(large[0] == new Rect(3240, 12, 477, 594) && large[1].TopLeft == new Point(2829, 12) &&
                large[2].TopLeft == new Point(2829, 240), "scale legacy MINI DIPs exactly once, keep physical card pixels");
            Require(PlaceDesktop(taskbar, p, 396)[0].Left == 150 && PlaceDesktop(hd, p, 396).SequenceEqual(single),
                "a temporary taskbar change clamps windows without replacing preferred anchors");

            PlaceDesktop(dual, p, 396, 0, new Rect(-1640, -226, 318, 396));
            var both = PlaceDesktop(dual, p, 396, 1, new Rect(-20, 70, 330, 178));
            CheckPlacement(both, main.Work, left.Work);
            Require(both[0].TopLeft == new Point(-1640, -226) && both[0].Height == 495 &&
                both[1] == new Rect(0, 70, 264, 142) && left.Work.Contains(both[2]) && both[2].Width == 330,
                "negative coordinates, mixed DPI and dropping across the monitor seam");
            var copy = dual.Read(p);
            copy[0] = 0;
            Require(dual.Read(p)[0] == -1640 && p.Save(), "reads are independent and layouts persist");
            p = Prefs.Load();
            Require(PlaceDesktop(hd, p, 396).SequenceEqual(single) && PlaceDesktop(reordered, p, 396).SequenceEqual(both) &&
                PlaceDesktop(uhd, p, 396).SequenceEqual(large), "unplug, reconnect and restore positions after restart");
            dual.Reset(p, 1);
            var reset = dual.Read(p);
            Require(reset[2] == null && reset[3] == null && reset[0] == -1640 && reset[4] == both[2].Left,
                "reset a single card");
            uhd.Reset(p, -1);
            Require(p.Save(), "save per-desktop resets");
            p = Prefs.Load();
            Require(uhd.Read(p).All(v => !v.HasValue) && dual.Read(p).SequenceEqual(reset) &&
                PlaceDesktop(hd, p, 396).SequenceEqual(single) && p.WidgetX == 2160 && p.WeatherX == 2829,
                "reset all on one desktop without importing legacy anchors again or clearing another desktop");

            p.DesktopLayouts[hd.Key] = new int?[] { 130, 50, 130, 260, 130, 520 };
            var compact = PlaceDesktop(hd, p, 138);
            p.MiniNote = false;
            Require(PlaceDesktop(hd, p, 138)[2].IsEmpty, "hidden note reserves no space");
            p.MiniNote = true;
            CheckPlacement(PlaceDesktop(hd, p, 396), main.Work);
            Require(PlaceDesktop(hd, p, 138).SequenceEqual(compact), "show note and restore anchors after MINI shrinks");
            var tiny = new Rect(0, 0, 280, 160);
            CheckPlacement(PlaceDesktop(new DesktopLayout(new DesktopLayout.Display(tiny, tiny, 144)), p, 396), tiny);

            var fixture = new { Notes = new[] { "保留" }, MiniCompact = true, DesktopLayouts = new Dictionary<string, object> {
                { hd.Key, hd.Read(p) }, { dual.Key, new object[] { "invalid", 5, 2, 4, 10, 0 } }
            } };
            File.WriteAllText(Prefs.FilePath, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(fixture));
            p = Prefs.Load();
            Require(p.CurrentNote == "保留" && p.MiniCompact && PlaceDesktop(hd, p, 138).SequenceEqual(compact),
                "a damaged entry must not discard notes, preferences or another layout");
            Console.WriteLine("PASS   desktop layouts, mixed DPI, hot-plug, collision handling, reset and migration");
        }

        static void CheckNotes()
        {
            // Prefs.Folder points into the private compatibility test directory.
            // Use actual old JSON so the new serializer cannot supply Notes.
            File.WriteAllText(Prefs.FilePath, @"{""Revision"":6,""NoteText"":""下班后取快递\n记得带伞""}");
            var notes = Prefs.Load();
            const string first = "下班后取快递\n记得带伞", second = "周六上午修好键盘";
            Require(notes.Notes.SequenceEqual(new[] { first }) && notes.NoteIndex == 0 &&
                notes.CurrentNote == first, "legacy NoteText migration");
            notes.AddNote();
            Require(notes.CurrentNote == "" && notes.NoteIndex == 1, "append a blank note");
            notes.CurrentNote = second;
            Require(notes.Save(), "save two notes");
            notes = Prefs.Load();
            Require(notes.Notes.SequenceEqual(new[] { first, second }) && notes.NoteIndex == 1 &&
                notes.CurrentNote == second, "Chinese notes and selection persist");
            notes.MoveNote(1);
            Require(notes.CurrentNote == first, "next note wraps");
            notes.MoveNote(-1);
            Require(notes.CurrentNote == second, "previous note wraps");
            notes.DeleteNote();
            Require(notes.CurrentNote == first && notes.NoteIndex == 0, "delete last and select neighbour");
            notes.DeleteNote();
            Require(notes.Save(), "save after deleting all notes");
            notes = Prefs.Load();
            Require(notes.Notes.Count == 0 && notes.NoteIndex == 0 && notes.CurrentNote == "" &&
                !File.ReadAllText(Prefs.FilePath).Contains("\"NoteText\""),
                "deleted legacy note stays deleted on reload");
            File.WriteAllText(Prefs.FilePath, @"{""Notes"":[],""NoteText"":""已删除""}");
            Require(Prefs.Load().Notes.Count == 0, "an explicit empty list wins over legacy text");
            foreach (int index in new[] { -1, 99 })
            {
                File.WriteAllText(Prefs.FilePath, @"{""Notes"":[""甲"",""乙""],""NoteIndex"":" +
                    index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
                notes = Prefs.Load();
                Require(notes.NoteIndex == (index < 0 ? 0 : 1) && notes.CurrentNote == (index < 0 ? "甲" : "乙"),
                    "clamp out-of-range note selection");
            }
        }

        static void CheckReports()
        {
            int percent; bool? charging;
            var b=new byte[64]; b[0]=0xcc; b[1]=0x12; b[2]=7; b[5]=5; b[6]=83;
            var c=(byte[])b.Clone(); c[2]=8; c[5]=1;
            Require(PeripheralReader.ParseStatus(true,b,c,out percent,out charging)&&percent==83&&charging==true,"headset status");
            b[5]=0xff; b[6]=0xaa;
            Require(!PeripheralReader.ParseStatus(true,b,c,out percent,out charging),"sleeping headset");
            b[0]=3; b[5]=0; b[6]=0;
            Require(!PeripheralReader.ParseStatus(false,b,null,out percent,out charging),"sleeping mouse");
            b[5]=86;
            Require(PeripheralReader.ParseStatus(false,b,null,out percent,out charging)&&percent==86&&charging==false,"OMNI status");
            b[5]=101;
            Require(!PeripheralReader.ParseStatus(false,b,null,out percent,out charging),"out of range");
            b[2]=8; b[5]=97;
            Require(!PeripheralReader.ParseStatus(false,b,null,out percent,out charging)&&
                !PeripheralReader.ParseStatus(true,new byte[5],null,out percent,out charging),"bad echo and truncated report");
            Console.WriteLine("PASS   peripheral report validation");
        }

        static void CheckBuilds()
        {
            foreach (int build in new[] { 9600, 10240, 17133, 17134, 19041, 19045, 21999, 22000, 22621, 26100 })
            {
                PlatformSupport.SimulatedBuild = build;
                bool win10 = build >= 10240 && build < 22000;
                Require(PlatformSupport.IsWindows10 == win10 && PlatformSupport.IsWindows11 == (build >= 22000), "OS detection");
                Require(Glass.SystemBackdrop == (build >= 22621), "DWM backdrop selection");
                Require(Glass.AccentState(0, false) == 0, "clear accent");
                if (win10)
                {
                    Require(Glass.AccentState(1, false) == 3 && Glass.AccentState(2, true) == 3, "low cost drag");
                    Require(Glass.AccentState(2, false) == (build < 17134 ? 3 : 4), "acrylic availability");
                }
                if (build >= 22000) Require(Glass.AccentState(2, true) == 4, "Windows 11 movement");
            }
            for (int frost = 0; frost <= 100; ++frost)
                Require(Glass.WidgetMode(frost) == (frost == 0 ? 0 : frost <= 50 ? 1 : 2), "widget frost");
            PlatformSupport.SimulatedBuild = null;
            Require(PlatformSupport.Build == Environment.OSVersion.Version.Build, "restore host detection");
            Require(!PlatformSupport.FrameworkOutdated, "host runtime");
            Console.WriteLine("PASS   10 build boundaries and widget material levels 0-100. Host build {0}", PlatformSupport.Build);
        }

        [STAThread]
        static int Main()
        {
            try
            {
                CheckBuilds();
                CheckReports();
                CheckClassicBar();
                Program.CreateApp();
                LiveBar.CheckMultipleBars();
                TaskbarGroup.CheckDisplays();
                Console.WriteLine("PASS   multi-display taskbars, mixed DPI, independent lenses, sampling, hot-plug and removal");
                foreach (int build in new[] { 19045, 22621 })
                {
                    PlatformSupport.SimulatedBuild = build;
                    Prefs.Folder = Path.Combine(Environment.CurrentDirectory, "profile-" + build);
                    Directory.CreateDirectory(Prefs.Folder);
                    CheckTilePositions();
                    CheckDesktopLayouts();
                    CheckNotes();
                    var old=new Prefs{Revision=5,IslandItems=new List<string>{"ram","cpu"}};
                    Require(old.Save(),"legacy profile created");
                    var imported=Prefs.Load();
                    Require(imported.Revision==6&&imported.IslandItems.Count==3&&imported.IslandItems.Last()=="peripherals"&&
                        imported.PeripheralEnabled&&imported.PeripheralBar&&imported.PeripheralMini,"legacy battery defaults");
                    new Relay.Main(true).CheckSettings();
                }
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally { PlatformSupport.SimulatedBuild = null; }
        }
    }
}
#endif
