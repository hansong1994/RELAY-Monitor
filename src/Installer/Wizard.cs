using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyProduct("RELAY Monitor")]
[assembly: AssemblyTitle("RELAY 界标 · 安装与卸载")]
[assembly: AssemblyVersion(Relay.PlatformSupport.AssemblyVersion)]
[assembly: AssemblyFileVersion(Relay.PlatformSupport.AssemblyVersion)]

namespace RelaySetup
{
    internal sealed class Wizard : Window
    {
        private static readonly Brush Ink = BrushOf(28, 31, 34), Muted = BrushOf(85, 92, 94);
        private static readonly Brush Yellow = BrushOf(255, 225, 40), Paper = BrushOf(241, 243, 242);
        private static readonly FontFamily Ya = new FontFamily("Microsoft YaHei UI");
        private static readonly FontFamily Din = new FontFamily("Bahnschrift, Microsoft YaHei UI");
        private readonly bool remove, upgrade, desktop, source;
        private string location;
        private int spaceRequest;
        private bool busy;
        private readonly Grid root = new Grid { Background = Paper };
        private readonly CheckBox option = new CheckBox { FontSize = 14, Foreground = Ink, Cursor = Cursors.Hand };

        [STAThread]
        private static void Main()
        {
            try
            {
#if REMOVE
                if (Shell.StartRemovalCopy()) return;
#endif
                bool first;
                using (var gate = new Mutex(true, @"Local\RelaySetup_496b74a2", out first))
                {
                    if (!first) { MessageBox.Show("请先完成另一个 RELAY 安装或卸载操作。", "RELAY"); return; }
                    var app = new Application();
                    var old = Shell.Installed();
#if REMOVE
                    if (old.Lines.Length == 0) { MessageBox.Show("此用户下没有可卸载的 RELAY。", "RELAY"); return; }
                    var window = new Wizard(true, false, false, old.Hash.ContainsKey("Relay-Source.zip"));
#else
                    if (Relay.PlatformSupport.FrameworkOutdated)
                    {
                        MessageBox.Show("当前 .NET Framework 版本过低。请安装微软 .NET Framework 4.8 或更高版本后重新运行安装程序。", "RELAY");
                        return;
                    }
                    var pkg = Payload.Read(Assembly.GetExecutingAssembly());
                    var window = new Wizard(false, old.Lines.Length > 0, old.Lines.Length == 0 || Shell.HasDesktop(),
                        pkg.Hash.ContainsKey("Relay-Source.zip"));
#endif
                    app.Run(window);
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "RELAY", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        internal Wizard(bool remove, bool upgrade, bool desktop, bool source, string path = null)
        {
            this.remove = remove; this.upgrade = upgrade; this.desktop = desktop; this.source = source;
            location = path ?? Shell.Folder;
            Title = (remove ? "卸载" : "安装") + " RELAY 界标";
            FontFamily = Ya;
            Width = Math.Min(552, SystemParameters.WorkArea.Width);
            Height = Math.Min(467, SystemParameters.WorkArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Content = new Viewbox { Stretch = Stretch.Uniform, Child = root };
            root.Width = 548;
            root.Height = 431;
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(72) });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(71) });
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args) { args.Cancel = busy; };
            Draw(false, false);
        }

        private static SolidColorBrush BrushOf(byte r, byte g, byte b)
        {
            var bsh = new SolidColorBrush(Color.FromRgb(r, g, b)); bsh.Freeze(); return bsh;
        }

        private static TextBlock Label(string s, double size, Brush color, bool bold = false)
        {
            return new TextBlock { Text = s, FontSize = size, FontFamily = Ya, Foreground = color,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center };
        }

        private static Button ButtonFor(string text, bool primary)
        {
            var b = new Button { Width = primary ? 128 : 84, Height = 37, Background = primary ? Yellow : Paper,
                BorderThickness = new Thickness(0), Padding = new Thickness(0), FontSize = 14, Foreground = Ink,
                FontWeight = FontWeights.SemiBold, Content = text, Cursor = Cursors.Hand, Margin = new Thickness(10, 0, 0, 0) };
            return b;
        }

        private void Browse(TextBox input)
        {
            try
            {
                using (var picker = new Forms.FolderBrowserDialog {
                    Description = "选择安装位置。将自动添加 RelayMonitor 文件夹，已选同名文件夹时直接使用。",
                    ShowNewFolderButton = true
                })
                {
                    if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                    input.Text = InstallPath.ForParent(picker.SelectedPath);
                    input.CaretIndex = input.Text.Length;
                    input.Focus();
                }
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        // Disk queries may take time. Only the latest edit can update the label.
        private async void PreviewSpace(TextBox input, TextBlock status, long size)
        {
            int request = ++spaceRequest;
            string required = "预计需要 " + Math.Ceiling(size / 1048576d) + " MB";
            status.Text = required;
            status.Foreground = Muted;
            status.ToolTip = null;
            if (!input.IsLoaded) return;
            await Task.Delay(280);
            if (request != spaceRequest || !input.IsLoaded) return;
            string path = input.Text;
            string initial = location;
            try
            {
                long free = await Task.Run(() => {
                    path = InstallPath.Normalize(path);
                    return InstallPath.CheckTarget(path, 0, upgrade &&
                        string.Equals(initial, path, StringComparison.OrdinalIgnoreCase));
                });
                if (request != spaceRequest || !input.IsLoaded) return;
                string available = free >= 1073741824 ? (free / 1073741824d).ToString("0.0") + " GB" :
                    Math.Floor(free / 1048576d) + " MB";
                status.Text = required + "    ·    " + char.ToUpperInvariant(path[0]) + " 盘可用 " + available;
                if (free < size)
                {
                    status.Text += "，请改选其他磁盘";
                    status.Foreground = BrushOf(173, 50, 28);
                }
            }
            catch (Exception ex)
            {
                if (request != spaceRequest || !input.IsLoaded) return;
                status.Text = required + "    ·    " + ex.Message.Split('\r', '\n')[0];
                status.ToolTip = ex.Message;
                status.Foreground = BrushOf(173, 50, 28);
            }
        }

        private TextBox PathControls(StackPanel panel, TextBlock desc, Button apply)
        {
            long size = Payload.Read(Assembly.GetExecutingAssembly()).Size;
            var title = new DockPanel();
            var reset = ButtonFor(upgrade ? "恢复原路径" : "恢复默认路径", false);
            AutomationProperties.SetName(reset, (string)reset.Content);
            reset.Height = 27;
            reset.Width = 94;
            reset.FontSize = 13;
            reset.ToolTip = location;
            DockPanel.SetDock(reset, Dock.Right);
            title.Children.Add(reset);
            title.Children.Add(Label("安装路径", 14, Ink, true));
            panel.Children.Add(title);

            var row = new DockPanel { Height = 40, Margin = new Thickness(0, 4, 0, 0) };
            var browse = ButtonFor("浏览…", false);
            browse.Background = Brushes.White;
            browse.Height = 40;
            browse.ToolTip = "选择文件夹后自动补全 RelayMonitor";
            AutomationProperties.SetName(browse, "浏览文件夹");
            DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(browse);
            var input = new TextBox {
                Text = location, FontSize = 13, Foreground = Ink, Background = Brushes.White,
                BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Ink,
                Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = location
            };
            AutomationProperties.SetName(input, "安装路径");
            row.Children.Add(input);
            panel.Children.Add(row);
            var status = Label("", 13, Muted);
            status.Margin = new Thickness(0, 9, 0, 0);
            status.TextWrapping = TextWrapping.NoWrap;
            status.TextTrimming = TextTrimming.CharacterEllipsis;
            // Keep the actual space or validation message available to screen readers.
            AutomationProperties.SetAutomationId(status, "目标盘空间");
            panel.Children.Add(status);

            string original = desc.Text;
            reset.Click += delegate { input.Text = location; input.SelectAll(); input.Focus(); };
            browse.Click += delegate { Browse(input); };
            input.TextChanged += delegate {
                input.ToolTip = input.Text;
                if (upgrade)
                {
                    bool move = !string.Equals(location, input.Text.Trim().Replace('/', '\\').TrimEnd('\\'),
                        StringComparison.OrdinalIgnoreCase);
                    apply.Content = move ? "迁移并更新" : "更新安装";
                    desc.Text = move ? "程序将迁移到新路径，设置、图片和便笺保留在原处。\n如果任务栏图标失效，请重新固定 RELAY。" : original;
                }
                PreviewSpace(input, status, size);
            };
            input.Loaded += delegate { PreviewSpace(input, status, size); };
            PreviewSpace(input, status, size);
            return input;
        }

        private void Draw(bool finished, bool retained)
        {
            ++spaceRequest;
            if (option.Parent is Panel) ((Panel)option.Parent).Children.Remove(option);
            root.Children.Clear();
            var top = new Grid { Background = Ink };
            var svg = new System.Xml.XmlDocument { XmlResolver = null };
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Endfield.svg")) svg.Load(stream);
            var logo = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(svg.DocumentElement.FirstChild.Attributes["d"].Value),
                Width = 38, Height = 42, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left,
                Fill = Yellow, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(27, 0, 0, 0)
            };
            top.Children.Add(logo);
            var name = Label("RELAY", 24, Brushes.White, true); name.FontFamily = Din; name.Margin = new Thickness(76, 1, 0, 0);
            top.Children.Add(name);
            var edition = Label("界标", 17, Brushes.White, true); edition.Margin = new Thickness(164, 0, 0, 0);
            top.Children.Add(edition);
            var version = Label(Relay.PlatformSupport.SystemName.ToUpperInvariant() + "  X64    /    " + Shell.Version, 13, Yellow, true);
            version.FontFamily = Din; version.HorizontalAlignment = HorizontalAlignment.Right;
            version.Margin = new Thickness(0, 0, 28, 0); top.Children.Add(version);
            root.Children.Add(top);

            var apply = ButtonFor(finished ? "完成" : remove ? "确认卸载" : upgrade ? "更新安装" : "立即安装", true);
            var panel = new StackPanel { Margin = new Thickness(28, 21, 28, 12) };
            Grid.SetRow(panel, 1); root.Children.Add(panel);
            string heading = finished ? (remove ? "卸载完成" : "安装完成") :
                (remove ? "卸载 RELAY 界标" : upgrade ? "更新 RELAY 界标" : "安装 RELAY 界标");
            panel.Children.Add(Label(heading, 24, Ink, true));
            string message;
            if (finished)
                message = remove ? "程序与快捷方式已移除。测温组件、个人配置和图片仍保存在本机。" :
                    "在「测温与显卡」首次启用后台测温需管理员确认。以后随 RELAY 自动启停。";
            else if (remove)
                message = "个人数据和共享测温服务会保留。\n如需移除服务，请先在「测温与显卡」中操作。";
            else
                message = upgrade ? "可以在原路径更新，也可以更换安装路径迁移程序。\n设置、图片和便笺会保留在原处。" :
                    "仅为当前用户安装，自动添加开始菜单快捷方式。\n设置、图片和便笺保存在用户目录。";
            if (finished && retained) message += " 部分已修改或占用的文件已保留。";
            var desc = Label(message, 13.5, Muted); desc.LineHeight = 22; desc.Margin = new Thickness(0, 9, 0, 16);
            panel.Children.Add(desc);
            TextBox input = null;
            if (!finished && !remove)
                input = PathControls(panel, desc, apply);
            else if (!finished || !remove)
            {
                var path = Label(location, 13, Ink);
                path.TextWrapping = TextWrapping.NoWrap; path.TextTrimming = TextTrimming.CharacterEllipsis;
                path.ToolTip = location;
                panel.Children.Add(new Border { Background = Brushes.White, Padding = new Thickness(12, 11, 12, 11),
                    Child = path, BorderBrush = Ink, BorderThickness = new Thickness(3, 0, 0, 0) });
            }
            if (!remove)
            {
                option.Content = finished ? "打开 RELAY 界标" : "创建桌面快捷方式";
                option.IsChecked = finished || desktop; option.IsEnabled = true;
                option.VerticalContentAlignment = VerticalAlignment.Center;
                option.Margin = new Thickness(1, 17, 0, 0); panel.Children.Add(option);
            }
            var footer = new Grid { Background = Brushes.White };
            Grid.SetRow(footer, 2); root.Children.Add(footer);
            var hint = Label(finished ? "已完成" : remove ? "当前用户" :
                source ? "含使用说明、许可和完整源码" : "含使用说明和许可", 13, Muted);
            hint.HorizontalAlignment = HorizontalAlignment.Left; hint.Margin = new Thickness(28, 0, 0, 0);
            footer.Children.Add(hint);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 28, 0) };
            footer.Children.Add(actions);
            var cancel = ButtonFor("取消", false);
            if (!finished)
            {
                cancel.IsCancel = true; cancel.Click += delegate { Close(); }; actions.Children.Add(cancel);
            }
            apply.IsDefault = !remove || finished;
            actions.Children.Add(apply);
            apply.Click += delegate
            {
                if (busy) return;
                if (finished)
                {
                    if (!remove && option.IsChecked == true)
                    {
                        try { Shell.StartApp(); }
                        catch (Exception ex) { MessageBox.Show(this, "安装成功，暂时无法启动。\n" + ex.Message, Title); }
                    }
                    Close(); return;
                }
                busy = true; apply.IsEnabled = cancel.IsEnabled = panel.IsEnabled = false;
                hint.Text = remove ? "正在卸载…" : "正在校验和安装…";
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    try
                    {
                        bool preserved = Shell.Run(remove, option.IsChecked == true, remove ? location : input.Text);
                        location = Shell.Folder;
                        Draw(true, preserved);
                    }
                    catch (Exception ex)
                    {
                        hint.Text = "请检查后重试";
                        MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                        apply.IsEnabled = cancel.IsEnabled = panel.IsEnabled = true;
                    }
                    finally { busy = false; }
                }));
            };
        }
    }
}
