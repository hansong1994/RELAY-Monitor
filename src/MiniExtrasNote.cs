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
        private bool confirmingNoteDelete;

        private void NoteChanged()
        {
            if (extras != null) extras.RefreshNote();
            changed();
        }

        private void NoteSelectionChanged()
        {
            if (noteWindow != null)
            {
                if (settings.Notes.Count == 0) noteWindow.Close();
                else ((NoteEditor)noteWindow).ShowCurrent();
            }
            NoteChanged();
        }

        private void MoveNote(int delta)
        {
            if (closed || confirmingNoteDelete || settings.Notes.Count < 2) return;
            int previous = settings.NoteIndex;
            settings.MoveNote(delta);
            if (previous != settings.NoteIndex) NoteSelectionChanged();
        }

        private void AddNote()
        {
            if (closed || confirmingNoteDelete) return;
            settings.AddNote();
            NoteSelectionChanged();
            EditNote();
        }

        private void DeleteNote()
        {
            var owner = noteWindow ?? (Window)extras;
            if (owner == null || !owner.IsVisible) return;
            ConfirmNoteDeletion(index =>
                MessageBox.Show(owner, "确定删除第 " + (index + 1) + " 条便笺吗？\n删除后无法恢复。",
                    "RELAY · 删除便笺", MessageBoxButton.OKCancel, MessageBoxImage.Warning,
                    MessageBoxResult.Cancel) == MessageBoxResult.OK && owner.IsVisible);
        }

        private void ConfirmNoteDeletion(Func<int,bool> confirm)
        {
            if (closed || confirmingNoteDelete || settings.Notes.Count == 0) return;
            int index = settings.NoteIndex;
            string original = settings.CurrentNote;
            confirmingNoteDelete = true;
            try { if (!confirm(index)) return; }
            finally { confirmingNoteDelete = false; }
            // A modal dialog pumps messages. Don't act on a different note or
            // a widget that was closed while the confirmation was open.
            if (closed || !settings.MiniNote || settings.Notes.Count == 0 ||
                settings.NoteIndex != index || settings.CurrentNote != original) return;
            settings.DeleteNote();
            NoteSelectionChanged();
        }

        // The desktop strip cannot receive keyboard focus. A normal, isolated
        // WPF window lets the input method handle Chinese composition and Enter.
        private void EditNote()
        {
            if (closed || confirmingNoteDelete || !IsVisible || extras == null || !settings.MiniNote) return;
            if (noteWindow == null) BuildNoteEditor().Show();
            else ((NoteEditor)noteWindow).FocusText();
        }

        private Window BuildNoteEditor()
        {
            if (noteWindow != null) return noteWindow;
            if (settings.Notes.Count == 0) { settings.AddNote(); NoteChanged(); }
            var editor = new NoteEditor(this);
            noteWindow = editor;
            editor.Closed += delegate { noteWindow = null; };
            return editor;
        }

        private sealed class NoteEditor : Window
        {
            private readonly Mini host;
            private readonly TextBlock position = Label("", 15, Gold, Din, true);
            private readonly TextBlock count = Label("", 12, Fixed(0xff51595c), Ya, false);
            private readonly ComboBox titles = new ComboBox {
                Height = 32, FontSize = 13, MaxDropDownHeight = 230, Background = Brushes.White,
                BorderBrush = Line, VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(9, 0, 4, 0), ToolTip = "按首行选择便笺"
            };
            private readonly TextBox text = new TextBox {
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 4096, FontSize = 16,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(16, 12, 16, 12),
                Background = Brushes.White, BorderBrush = Line, Foreground = Ink, CaretBrush = Ink
            };
            private readonly Button previous, next;
            private bool loading;

            internal NoteEditor(Mini owner)
            {
                host = owner;
                Title = "RELAY · 便笺";
                var bounds = SystemParameters.WorkArea.Size;
                var source = host.extras == null ? null : PresentationSource.FromVisual(host.extras) as HwndSource;
                if (source != null && source.CompositionTarget != null)
                {
                    var work = Screen.FromHandle(source.Handle).WorkingArea;
                    var scale = source.CompositionTarget.TransformToDevice;
                    bounds = new Size(work.Width / scale.M11, work.Height / scale.M22);
                }
                Width = Math.Min(480, bounds.Width);
                Height = Math.Min(380, bounds.Height);
                if (host.extras != null) { Left = host.extras.Left; Top = host.extras.Top; }
                WindowStyle = WindowStyle.None;
                WindowStartupLocation = WindowStartupLocation.Manual;
                ShowInTaskbar = false;
                Topmost = host.settings.WidgetPin;
                ResizeMode = ResizeMode.NoResize;
                Background = Fixed(0xfff2f4f4);
                FontFamily = Ya;
                UseLayoutRounding = true;
                WindowChrome.SetWindowChrome(this, new WindowChrome {
                    GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0),
                    CaptionHeight = 0, UseAeroCaptionButtons = false
                });
                var panel = new DockPanel();
                Content = new Border { Background = Background, BorderBrush = Line, BorderThickness = new Thickness(1), Child = panel };
                var header = new DockPanel { Background = Ink, Height = 44 };
                DockPanel.SetDock(header, Dock.Top);
                panel.Children.Add(header);
                var close = Control("\uE8BB", "关闭便笺", Close, 44, true);
                DockPanel.SetDock(close, Dock.Right);
                header.Children.Add(close);
                DockPanel.SetDock(position, Dock.Right);
                header.Children.Add(position);
                header.Children.Add(new Border { Background = Gold, Width = 5, Height = 17, Margin = new Thickness(16, 0, 9, 0) });
                header.Children.Add(Label("便笺", 16, Brushes.White, Ya, true));
                var caption = Label("NOTES", 12, Fixed(0xffb4babc), Din, true);
                caption.Margin = new Thickness(10, 2, 0, 0);
                header.Children.Add(caption);
                header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                    if (e.LeftButton == MouseButtonState.Pressed) DragMove();
                };

                var tools = new DockPanel { Margin = new Thickness(16, 14, 16, 0) };
                DockPanel.SetDock(tools, Dock.Top);
                panel.Children.Add(tools);
                previous = Control("\uE76B", "上一条便笺", () => host.MoveNote(-1), 32, true, true);
                next = Control("\uE76C", "下一条便笺", () => host.MoveNote(1), 32, true, true);
                foreach (var arrow in new[] { previous, next })
                {
                    arrow.Height = 32;
                    arrow.Background = Brushes.White;
                    arrow.Margin = new Thickness(0, 0, 5, 0);
                    tools.Children.Add(arrow);
                }
                var add = Control("＋  新增", "新增便笺", host.AddNote, 82, false);
                add.Margin = new Thickness(10, 0, 0, 0);
                DockPanel.SetDock(add, Dock.Right);
                tools.Children.Add(add);
                AutomationProperties.SetName(titles, "选择便笺");
                tools.Children.Add(titles);

                var footer = new DockPanel { Margin = new Thickness(16, 0, 16, 14) };
                DockPanel.SetDock(footer, Dock.Bottom);
                panel.Children.Add(footer);
                var done = Control("完成", "完成", Close, 82, false);
                done.ToolTip = "完成并收起  ·  Ctrl + Enter / Esc";
                DockPanel.SetDock(done, Dock.Right);
                footer.Children.Add(done);
                var remove = Control("删除", "删除便笺", host.DeleteNote, 69, false);
                remove.Background = Brushes.White;
                ((TextBlock)remove.Content).Foreground = Fixed(0xffa6342f);
                footer.Children.Add(remove);
                count.Margin = new Thickness(14, 0, 0, 0);
                footer.Children.Add(count);
                AutomationProperties.SetName(text, "便笺内容");
                panel.Children.Add(text);

                titles.SelectionChanged += delegate {
                    if (!loading && titles.SelectedIndex >= 0) host.MoveNote(titles.SelectedIndex - host.settings.NoteIndex);
                };
                text.TextChanged += delegate {
                    if (loading || host.noteWindow != this || host.settings.Notes.Count == 0) return;
                    // Persist each keystroke through the app's debounced settings writer.
                    host.settings.CurrentNote = text.Text;
                    int index = host.settings.NoteIndex;
                    ((TextBlock)titles.Items[index]).Text = FirstLine(index);
                    UpdateCount();
                    host.NoteChanged();
                };
                PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (titles.IsDropDownOpen) return;
                    if (e.Key == Key.Escape || (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control))
                    {
                        e.Handled = true;
                        Close();
                    }
                };
                Loaded += delegate { host.PositionEditor(this); FocusText(); text.ScrollToEnd(); };
                ShowCurrent();
            }

            private string FirstLine(int index)
            {
                string value = (host.settings.Notes[index] ?? "").TrimStart();
                int end = value.IndexOfAny(new[] { '\r', '\n' });
                if (end >= 0) value = value.Substring(0, end).TrimEnd();
                return (index + 1).ToString("00") + "    " + (value.Length == 0 ? "空白便笺" : value.Replace('\t', ' '));
            }

            internal void ShowCurrent()
            {
                var p = host.settings;
                loading = true;
                try
                {
                    if (titles.Items.Count != p.Notes.Count)
                    {
                        titles.Items.Clear();
                        for (int i = 0; i < p.Notes.Count; i++)
                        {
                            var label = Label(FirstLine(i), 13, Ink, Ya, false);
                            label.TextTrimming = TextTrimming.CharacterEllipsis;
                            label.MaxWidth = 228;
                            titles.Items.Add(label);
                        }
                    }
                    titles.SelectedIndex = p.NoteIndex;
                    previous.IsEnabled = next.IsEnabled = titles.IsEnabled = p.Notes.Count > 1;
                    position.Text = (p.NoteIndex + 1).ToString("00") + "   /   " + p.Notes.Count.ToString("00");
                    // Clear undo even if the two notes happen to have identical text.
                    text.IsUndoEnabled = false;
                    text.Text = p.CurrentNote;
                    text.CaretIndex = text.Text.Length;
                    text.ScrollToEnd();
                    UpdateCount();
                }
                finally { text.IsUndoEnabled = true; loading = false; }
                if (IsActive && !titles.IsDropDownOpen) text.Focus();
            }

            private void UpdateCount()
            {
                count.Text = "本机自动保存    " + text.Text.Length + " / " + text.MaxLength;
            }

            internal void FocusText()
            {
                Activate();
                text.Focus();
            }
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
            // Keep the desktop note controls accessible beside a large editor.
            if (y + height > work.Bottom)
            {
                int left = Math.Min(tile.Left, main.Left) - width - 8;
                int right = Math.Max(tile.Right, main.Right) + 8;
                y = tile.Bottom - height;
                if (left >= work.Left) x = left;
                else if (right + width <= work.Right) x = right;
                else if (tile.Top - height - 8 >= work.Top) y = tile.Top - height - 8;
            }
            x = Math.Max(work.Left, Math.Min(x, work.Right - width));
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - height));
            SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x215);
        }
    }
}
