using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Pixels = System.Drawing.Rectangle;
using Space = Relay.Taskbar.Space;

namespace Relay
{
    internal static class Win10Taskbar
    {
        // WCA_ACCENT_POLICY accepts a tint and one fixed blur, not a radius.
        internal static int AccentState(int blur)
        {
            return blur > 0 ? 3 : 2; // BLURBEHIND / TRANSPARENTGRADIENT
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string title);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);

        private static IntPtr Child(IntPtr parent, string name)
        {
            return parent == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(parent, IntPtr.Zero, name, null);
        }

        private static IntPtr ListIn(IntPtr parent, bool direct, Func<IntPtr, string, IntPtr> child, out IntPtr band)
        {
            band = IntPtr.Zero;
            if (parent == IntPtr.Zero) return IntPtr.Zero;
            var host = child(parent, "MSTaskSwWClass");
            var list = host == IntPtr.Zero ? IntPtr.Zero : child(host, "MSTaskListWClass");
            if (list == IntPtr.Zero && direct)
            {
                host = parent;
                list = child(host, "MSTaskListWClass");
            }
            if (list != IntPtr.Zero) band = host;
            return list;
        }

        // A secondary tray can omit the rebar and/or switcher. Never search
        // outside the supplied tray (a null FindWindowEx parent means desktop).
        internal static IntPtr FindList(IntPtr tray, bool secondary, Func<IntPtr, string, IntPtr> child, out IntPtr band)
        {
            band = IntPtr.Zero;
            if (tray == IntPtr.Zero) return IntPtr.Zero;
            var list = ListIn(child(tray, "ReBarWindow32"), secondary, child, out band);
            if (!secondary || list != IntPtr.Zero) return list;
            list = ListIn(child(tray, "WorkerW"), true, child, out band);
            if (list != IntPtr.Zero) return list;
            return ListIn(tray, true, child, out band);
        }

        private static Space? Measure(IntPtr hwnd, Pixels tray, double scale)
        {
            Bounds r;
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out r) ||
                r.Bottom <= tray.Top || r.Top >= tray.Bottom) return null;
            int left = Math.Max(r.Left, tray.Left), right = Math.Min(r.Right, tray.Right);
            if (right <= left) return null;
            return new Space((left - tray.Left) / scale, (right - tray.Left) / scale);
        }

        private static readonly string[] EdgeControls = {
            "Start", "StartButton", "SearchButton", "TrayNotifyWnd", "ClockButton",
            "TrayClockWClass", "TrayShowDesktopButtonWClass"
        };

        private static Space? Viewport(IntPtr tray, IntPtr band, IntPtr list, Pixels rect, double scale, bool secondary)
        {
            Space? bounds = Measure(list, rect, scale), clip = Measure(band, rect, scale);
            if (!bounds.HasValue || !clip.HasValue) return null;
            double left = Math.Max(bounds.Value.Left, clip.Value.Left);
            double right = Math.Min(bounds.Value.Right, clip.Value.Right);
            // With no separate switcher HWND, a wide list may extend behind
            // the clock or Start. Keep only the clear side of each overlap.
            if (secondary) foreach (string name in EdgeControls)
            {
                Space? edge = Measure(Child(tray, name), rect, scale);
                if (!edge.HasValue || edge.Value.Right <= left || edge.Value.Left >= right) continue;
                if (edge.Value.Left - left < right - edge.Value.Right) left = edge.Value.Right;
                else right = edge.Value.Left;
            }
            if (right <= left) return null;
            return new Space(left, right);
        }

        // Scan only the classic app band. The rebar can also host toolbars,
        // news, or a search field which a tray-wide UIA scan may not expose.
        // Called on the existing MTA worker. All coordinates returned are DIP.
        internal static List<Space> GetSpaces(IntPtr tray, Pixels rect, double scale, bool locate,
                                              out Space? start, out Space? search, bool secondary = false)
        {
            start = search = null;
            if (locate)
            {
                start = Measure(Child(tray, "Start"), rect, scale) ?? Measure(Child(tray, "StartButton"), rect, scale);
                search = Measure(Child(tray, "SearchButton"), rect, scale);
            }
            IntPtr band;
            IntPtr list = FindList(tray, secondary, Child, out band);
            if (list == IntPtr.Zero) return null;
            var viewport = Viewport(tray, band, list, rect, scale, secondary);
            if (!viewport.HasValue) return null;
            List<Space> occupied = ReadButtons(list, rect, scale, viewport.Value);
            // Explorer can reflow while UIA is running. Discard a stale sample.
            IntPtr currentBand;
            if (FindList(tray, secondary, Child, out currentBand) != list || band != currentBand ||
                !viewport.Equals(Viewport(tray, band, list, rect, scale, secondary))) return null;
            return FreeSpace(viewport.Value, occupied);
        }

        internal static List<Space> ReadButtons(IntPtr list, Pixels rect, double scale, Space? viewport = null)
        {
            var occupied = new List<Space>();
            bool hasButton = false;
            var root = AutomationElement.FromHandle(list);
            var cache = new CacheRequest();
            cache.Add(AutomationElement.ControlTypeProperty);
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.AutomationElementMode = AutomationElementMode.None;
            using (cache.Activate())
            {
                foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    var item = element.Cached;
                    var type = item.ControlType;
                    if (type == ControlType.ToolBar || type == ControlType.Pane || type == ControlType.Group ||
                        type == ControlType.Window || type == ControlType.List) continue;
                    var box = item.BoundingRectangle;
                    if (box.IsEmpty || box.Width < 2 || box.Height < 4 ||
                        box.Bottom <= rect.Top || box.Top >= rect.Bottom ||
                        box.Right <= rect.Left || box.Left >= rect.Right) continue;
                    var area = new Space((box.Left - rect.Left) / scale, (box.Right - rect.Left) / scale);
                    if (viewport.HasValue && (area.Right <= viewport.Value.Left || area.Left >= viewport.Value.Right)) continue;
                    if (type == ControlType.Button || type == ControlType.ListItem || type == ControlType.MenuItem ||
                        type == ControlType.SplitButton || type == ControlType.TabItem || type == ControlType.CheckBox)
                        hasButton = true;
                    occupied.Add(area);
                }
            }
            // A partial MSAA/UIA tree containing only labels or a scroll bar
            // does not establish that the rest of the band is free.
            if (!hasButton) occupied.Clear();
            return occupied;
        }

        internal static List<Space> FreeSpace(Space list, List<Space> occupied)
        {
            // Reserve the whole group, even if UIA skips a button or the taskbar
            // has several rows. Never infer that an unreadable band is empty.
            var gaps = new List<Space>();
            double first = list.Right, last = list.Left;
            if (occupied == null || list.Width < 40) return gaps;
            foreach (Space button in occupied)
            {
                if (!(button.Width > 0 && button.Right > list.Left && button.Left < list.Right)) continue;
                first = Math.Min(first, button.Left);
                last = Math.Max(last, button.Right);
            }
            if (last <= first) return gaps;
            if (first - list.Left >= 40) gaps.Add(new Space(list.Left + 8, first - 8));
            if (list.Right - last >= 40) gaps.Add(new Space(last + 8, list.Right - 8));
            return gaps;
        }
    }
}
