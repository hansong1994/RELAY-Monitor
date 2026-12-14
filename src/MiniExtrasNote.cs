using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Screen = System.Windows.Forms.Screen;

namespace Relay
{
    internal sealed partial class Mini
    {
        // The desktop strip cannot receive keyboard focus. A normal, isolated
        // WPF window lets the input method handle Chinese composition and Enter.
        private void EditNote()
        {
            if (closed || !IsVisible || extras == null || !settings.MiniNote) return;
            if (noteWindow != null) { noteWindow.Activate(); return; }
            noteWindow = BuildNoteEditor();
            noteWindow.Show();
        }

        private Window BuildNoteEditor()
        {
            var editor = new Window {
                Title = "RELAY · 便笺", Width = 314, Height = 258, Left = extras.Left, Top = extras.Top,
                WindowStyle = WindowStyle.None, WindowStartupLocation = WindowStartupLocation.Manual,
                ShowInTaskbar = false, Topmost = settings.WidgetPin, ResizeMode = ResizeMode.NoResize,
                Background = Fixed(0xfff2f4f4), FontFamily = Ya, UseLayoutRounding = true
            };
            WindowChrome.SetWindowChrome(editor, new WindowChrome {
                GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0),
                CaptionHeight = 0, UseAeroCaptionButtons = false
            });
            var panel = new DockPanel();
            editor.Content = new Border { BorderBrush = Line, BorderThickness = new Thickness(1), Child = panel };
            var header = new DockPanel { Background = Ink, Height = 40 };
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(header);
            var close = Control("\uE8BB", "关闭便笺", editor.Close, 40, true);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(new Border { Background = Gold, Width = 5, Height = 16, Margin = new Thickness(15, 0, 9, 0) });
            header.Children.Add(Label("便笺", 15, Brushes.White, Ya, true));
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                if (e.LeftButton == MouseButtonState.Pressed) editor.DragMove();
            };

            var footer = new DockPanel { Margin = new Thickness(14, 0, 14, 12) };
            DockPanel.SetDock(footer, Dock.Bottom);
            panel.Children.Add(footer);
            var done = Control("完成", "完成", editor.Close, 70, false);
            DockPanel.SetDock(done, Dock.Right);
            footer.Children.Add(done);
            var count = Label("", 12, Fixed(0xff51595c), Ya, false);
            footer.Children.Add(count);

            var text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxLength = 4096, FontSize = 15, Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(13, 12, 13, 10), Background = Brushes.White, BorderBrush = Line,
                Foreground = Ink, CaretBrush = Ink, Text = settings.NoteText ?? "" };
            AutomationProperties.SetName(text, "便笺内容");
            panel.Children.Add(text);
            Action refresh = delegate { count.Text = "本机自动保存    " + text.Text.Length + " / " + text.MaxLength; };
            refresh();
            text.TextChanged += delegate {
                // Store immediately in memory. Changed uses the app's existing
                // delayed write and exit path, even when MINI is hidden mid-edit.
                settings.NoteText = text.Text;
                refresh();
                if (extras != null) extras.RefreshNote();
                changed();
            };
            editor.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape || (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control))
                {
                    e.Handled = true;
                    editor.Close();
                }
            };
            editor.Closed += delegate { noteWindow = null; };
            editor.Loaded += delegate {
                PositionEditor(editor);
                editor.Activate();
                text.Focus();
                text.CaretIndex = text.Text.Length;
                text.ScrollToEnd();
            };
            return editor;
        }

        private void PositionEditor(Window editor)
        {
            if (extras == null) return;
            var handle = new WindowInteropHelper(editor).Handle;
            var anchor = new WindowInteropHelper(extras).Handle;
            Bounds tile, dialog, main;
            if (!GetWindowRect(handle, out dialog) || !GetWindowRect(anchor, out tile) ||
                !GetWindowRect(new WindowInteropHelper(this).Handle, out main)) return;
            var work = Screen.FromHandle(anchor).WorkingArea;
            int width = dialog.Right - dialog.Left, height = dialog.Bottom - dialog.Top;
            int x = tile.Right <= main.Left ? tile.Right - width : tile.Left;
            int y = tile.Bottom + 8;
            if (y + height > work.Bottom) y = tile.Bottom - height;
            x = Math.Max(work.Left, Math.Min(x, work.Right - width));
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - height));
            SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x215);
        }
    }
}
