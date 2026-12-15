#if RELAY_COMPAT_TEST
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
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

        void PageCheck(int id, Size size)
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
            var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string path = PlatformSupport.Build + "-page-" + id + ".png";
            using (var output = File.Create(path)) encoder.Save(output);
        }

        void SetCheckSlider(string label, int value)
        {
            var slider = DescendantsOf<Slider>(body).Single(x => AutomationProperties.GetName(x) == label);
            slider.Value = value;
            CompatibilityTests.Require(slider.Value == value, label);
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
            Console.WriteLine("PASS   build {0}: 10 WPF pages and settings round trip", PlatformSupport.Build);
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
                CheckClassicBar();
                Program.CreateApp();
                foreach (int build in new[] { 19045, 22621 })
                {
                    PlatformSupport.SimulatedBuild = build;
                    Prefs.Folder = Path.Combine(Environment.CurrentDirectory, "profile-" + build);
                    Directory.CreateDirectory(Prefs.Folder);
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
