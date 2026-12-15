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

        private static Space? Measure(IntPtr hwnd, Pixels tray, double scale)
        {
            Bounds r;
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out r) ||
                r.Bottom <= tray.Top || r.Top >= tray.Bottom) return null;
            int left = Math.Max(r.Left, tray.Left), right = Math.Min(r.Right, tray.Right);
            if (right <= left) return null;
            return new Space((left - tray.Left) / scale, (right - tray.Left) / scale);
        }

        // Scan only the classic app band. The rebar can also host toolbars,
        // news, or a search field which a tray-wide UIA scan may not expose.
        // Called on the existing MTA worker. All coordinates returned are DIP.
        internal static List<Space> GetSpaces(IntPtr tray, Pixels rect, double scale, bool locate,
                                              out Space? start, out Space? search)
        {
            start = search = null;
            if (locate)
            {
                start = Measure(Child(tray, "Start"), rect, scale) ?? Measure(Child(tray, "StartButton"), rect, scale);
                search = Measure(Child(tray, "SearchButton"), rect, scale);
            }
            IntPtr rebar = Child(tray, "ReBarWindow32");
            IntPtr band = Child(rebar, "MSTaskSwWClass");
            IntPtr list = Child(band, "MSTaskListWClass");
            Space? bounds = Measure(list, rect, scale), clip = Measure(band, rect, scale);
            if (!bounds.HasValue || !clip.HasValue) return null;
            Space viewport = new Space(Math.Max(bounds.Value.Left, clip.Value.Left),
                                       Math.Min(bounds.Value.Right, clip.Value.Right));
            List<Space> occupied = ReadButtons(list, rect, scale);
            // Explorer can reflow while UIA is running. Discard a stale sample.
            if (!bounds.Equals(Measure(list, rect, scale)) || !clip.Equals(Measure(band, rect, scale))) return null;
            return FreeSpace(viewport, occupied);
        }

        internal static List<Space> ReadButtons(IntPtr list, Pixels rect, double scale)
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
                    if (type == ControlType.Button || type == ControlType.ListItem || type == ControlType.MenuItem ||
                        type == ControlType.SplitButton || type == ControlType.TabItem || type == ControlType.CheckBox)
                        hasButton = true;
                    occupied.Add(new Space((box.Left - rect.Left) / scale, (box.Right - rect.Left) / scale));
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
