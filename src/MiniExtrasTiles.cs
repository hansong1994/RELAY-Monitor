using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace Relay
{
    internal sealed partial class Mini
    {
        // The preview and the floating strip use the same controls. The preview
        // has no window handles, timers or input handlers of its own.
        internal sealed partial class ExtraTiles : StackPanel
        {
            internal const int TileWidth = 264;
            const int NoteHeight = 216;
            readonly Prefs p;
            readonly Mini host;
            internal readonly SolidColorBrush Tint = new SolidColorBrush();
            static readonly Brush Secondary = Fixed(0xff474d50);
            static readonly Brush Mist = Fixed(0xffe4eef3);
            readonly TextBlock time = Label("", 49, Brushes.White, Din, true);
            readonly TextBlock seconds = Label("", 21, Gold, Din, true);
            readonly TextBlock date = Label("", 15, Mist, Din, true);
            readonly TextBlock weekday = Label("", 13, Mist, Ya, true);
            readonly TextBlock city = Label("", 15, Brushes.White, Ya, true);
            readonly TextBlock temperature = Label("", 30, Brushes.White, Din, true);
            readonly TextBlock condition = Label("", 13, Mist, Ya, true);
            readonly TextBlock weatherOnly = Label("", 21, Brushes.White, Ya, true);
            readonly Border sky = new Border { Width = 58, Height = 48 };
            readonly Border terrain = new Border { IsHitTestVisible = false };
            readonly Grid header = new Grid { ClipToBounds = true };
            readonly StackPanel left = new StackPanel { VerticalAlignment = V.Center };
            readonly StackPanel calendar = new StackPanel();
            readonly StackPanel weather = new StackPanel { VerticalAlignment = V.Center };
            readonly TextBlock memo = Label("", 14, Ink, Ya, false);
            readonly TextBlock position = Label("", 14, Ink, Din, true);
            readonly FrameworkElement noteCard, clock, day, place, forecast, only;
            Button remove, prev, next;
            string lastIcon;

            static int HeaderHeight(Prefs settings)
            {
                if (settings.MiniWeather)
                    return settings.MiniClock && settings.MiniDate ? 142 :
                        settings.MiniClock || settings.MiniDate ? 116 : 94;
                return settings.MiniClock ? (settings.MiniDate ? 110 : 82) : settings.MiniDate ? 66 : 0;
            }

            internal static int BlockHeight(Prefs p)
            {
                return HeaderHeight(p) + (p.MiniNote ? NoteHeight : 0);
            }

            internal ExtraTiles(Prefs settings, Mini owner)
            {
                p = settings;
                host = owner;
                Width = TileWidth;
                Background = Tint;
                ClipToBounds = true;
                TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
                header.Background = new LinearGradientBrush(Color.FromArgb(242, 21, 29, 35),
                    Color.FromArgb(214, 51, 74, 90), 24);
                terrain.OpacityMask = new LinearGradientBrush(Colors.Transparent, Colors.White, 0);
                header.Children.Add(terrain);

                // Keep the clock and weekday aligned even if the city is very long.
                var line = new DockPanel { LastChildFill = true, Margin = new Thickness(16, 0, 14, 0) };
                sky.HorizontalAlignment = H.Center;
                temperature.HorizontalAlignment = condition.HorizontalAlignment = H.Center;
                weather.Children.Add(sky);
                weather.Children.Add(Fit(temperature, H.Center));
                weather.Children.Add(Fit(condition, H.Center));
                forecast = ActionArea(weather, "天气设置", OpenWeather);
                forecast.Width = 71;
                forecast.Margin = new Thickness(7, 0, 0, 0);
                DockPanel.SetDock(forecast, Dock.Right);
                line.Children.Add(forecast);
                line.Children.Add(left);
                header.Children.Add(line);

                var location = new DockPanel { Height = 25, LastChildFill = true };
                location.Children.Add(new System.Windows.Shapes.Path {
                    Data = Geometry.Parse("M0,6 L15,0 L9,16 L6.5,8.5 Z"), Fill = Gold,
                    VerticalAlignment = V.Center, Margin = new Thickness(0,0,6,0)
                });
                city.TextTrimming = TextTrimming.CharacterEllipsis;
                location.Children.Add(city);
                place = ActionArea(location, "定位与天气设置", OpenWeather);
                left.Children.Add(place);
                var digits = new StackPanel { Orientation = Orientation.Horizontal };
                seconds.VerticalAlignment = V.Bottom;
                seconds.Margin = new Thickness(5,0,0,9.5);
                digits.Children.Add(time);
                digits.Children.Add(seconds);
                clock = Fit(digits);
                AutomationProperties.SetName(clock, "时间");
                left.Children.Add(clock);
                calendar.Children.Add(date);
                calendar.Children.Add(weekday);
                day = Fit(calendar);
                AutomationProperties.SetName(day, "日期");
                left.Children.Add(day);
                only = ActionArea(Fit(weatherOnly), "查看天气", OpenWeather);
                left.Children.Add(only);

                Children.Add(header);
                noteCard = Notes();
                Children.Add(noteCard);
                if (host == null) IsHitTestVisible = false;
                else header.MouseLeftButtonDown += (sender,e) => host.MoveGroup(e, null);
            }

            static Viewbox Fit(UIElement item, H align = H.Left)
            {
                return new Viewbox { Child = item, HorizontalAlignment = align,
                    Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            }

            Button ActionArea(UIElement child, string label, Action action)
            {
                var button = new Button { Content = child, Focusable = false, Padding = new Thickness(0),
                    BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                    HorizontalContentAlignment = H.Stretch, VerticalContentAlignment = V.Stretch };
                AutomationProperties.SetName(button, label);
                if (host != null) button.Click += delegate { action(); };
                return button;
            }

            void OpenWeather()
            {
                if (host != null && host.OpenWeather != null) host.OpenWeather();
            }

            internal void Configure(Color color)
            {
                Tint.Color = color;
                Tint.Opacity = .98 - .0055 * p.WidgetTransparency;
                Height = BlockHeight(p);
                Visibility = Height > 0 ? Visibility.Visible : Visibility.Collapsed;
                header.Height = HeaderHeight(p);
                header.Visibility = header.Height == 0 ? Visibility.Collapsed : Visibility.Visible;
                terrain.Background = Contours.TaskbarTexture;
                terrain.Opacity = p.MapDensity * .0038;
                bool single = !p.MiniClock && !p.MiniDate;
                bool splitDay = !p.MiniClock && p.MiniWeather;
                clock.Visibility = p.MiniClock ? Visibility.Visible : Visibility.Collapsed;
                day.Visibility = p.MiniDate ? Visibility.Visible : Visibility.Collapsed;
                left.HorizontalAlignment = p.MiniWeather ? H.Stretch : H.Center;
                day.HorizontalAlignment = p.MiniWeather ? H.Left : H.Center;
                clock.HorizontalAlignment = p.MiniWeather ? H.Left : H.Center;
                time.FontSize = p.MiniWeather ? 49 : 53;
                clock.Margin = new Thickness(0, p.MiniWeather ? 6 : 0, 0, 0);
                date.FontSize = p.MiniClock ? 15 : splitDay ? 25 : 29;
                weekday.FontSize = p.MiniClock || splitDay ? 13 : 17;
                calendar.Orientation = splitDay ? Orientation.Vertical : Orientation.Horizontal;
                weekday.Margin = splitDay ? new Thickness(0,1,0,0) : new Thickness(10,0,0,1);
                day.Margin = new Thickness(0,splitDay ? 5 : 0,0,0);
                forecast.Visibility = place.Visibility = p.MiniWeather ? Visibility.Visible : Visibility.Collapsed;
                only.Visibility = single && p.MiniWeather ? Visibility.Visible : Visibility.Collapsed;
                condition.Visibility = temperature.Visibility = single ? Visibility.Collapsed : Visibility.Visible;
                noteCard.Visibility = p.MiniNote ? Visibility.Visible : Visibility.Collapsed;
                Refresh();
            }

            static void Set(TextBlock text, string value)
            {
                if (text.Text != value) text.Text = value;
            }

            internal void Refresh()
            {
                var now = DateTime.Now;
                if (p.MiniClock)
                {
                    Set(time, now.ToString("HH:mm", CultureInfo.InvariantCulture));
                    Set(seconds, now.ToString("ss", CultureInfo.InvariantCulture));
                }
                if (p.MiniDate)
                {
                    Set(date, now.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture));
                    Set(weekday, "星期" + "日一二三四五六"[(int)now.DayOfWeek]);
                }
                if (p.MiniWeather) RefreshWeather(now);
                if (p.MiniNote) RefreshNote();
            }

            void RefreshWeather(DateTime now)
            {
                string name = Weather.City;
                if (string.IsNullOrWhiteSpace(name) && p.WeatherMode == 3) name = p.WeatherCity;
                string report = string.IsNullOrWhiteSpace(Weather.ShortText) ? "天气未设置" : Weather.ShortText;
                Set(city, string.IsNullOrWhiteSpace(name) ? "本地天气" : name.Trim().Replace('\r',' ').Replace('\n',' '));
                int space = report.IndexOf(' ');
                bool hasTemperature = space > 0 && report.Contains("°C");
                string state = hasTemperature ? report.Substring(0,space) : report;
                string temp = hasTemperature ? report.Substring(space+1) : "—";
                Set(temperature, temp);
                Set(condition, state);
                Set(weatherOnly, hasTemperature ? temp + "  " + state : state);
                bool night = now.Hour < 6 || now.Hour >= 18;
                string key = state + (night ? "PM" : "AM");
                if (key != lastIcon)
                {
                    sky.Child = WeatherIcon(state, night);
                    lastIcon = key;
                }
                string tip = string.IsNullOrWhiteSpace(Weather.Tooltip) ? "点击设置天气" : Weather.Tooltip;
                if (!Equals(forecast.ToolTip,tip)) forecast.ToolTip = place.ToolTip = only.ToolTip = tip;
            }

            // Keep the desktop shortcuts inside the glass tile, with the same
            // commands in the keyboard-capable editor.
            Button NoteButton(string glyph, string hint, Action action, bool accent = false)
            {
                var icon = Label(glyph, 14, Ink, Icons, false);
                icon.HorizontalAlignment = H.Center;
                var button = ActionArea(icon, hint, action);
                button.ToolTip = hint;
                button.Width = 30;
                button.Height = 28;
                if (accent) button.Background = Gold;
                return button;
            }

            FrameworkElement Notes()
            {
                var panel = new DockPanel { Height = NoteHeight, Background = Fixed(0x58ffffff) };
                var tools = new DockPanel { LastChildFill = true, Height = 43, Margin = new Thickness(15,1,10,0) };
                var create = NoteButton("\uE710","新增便笺", delegate { host.AddNote(); }, true);
                remove = NoteButton("\uE74D","删除便笺",delegate { host.DeleteNote(); });
                remove.Margin = new Thickness(0,0,6,0);
                DockPanel.SetDock(create, Dock.Right);
                DockPanel.SetDock(remove, Dock.Right);
                tools.Children.Add(create);
                tools.Children.Add(remove);
                tools.Children.Add(new Border { Height = 16, Width = 4, Background = Gold, Margin = new Thickness(0,0,8,0) });
                var heading = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent,
                    ToolTip = "拖动标题可移动整组工具" };
                heading.Children.Add(Label("便笺", 16, Ink, Ya, true));
                var name = Label("NOTES", 11, Secondary, Din, true);
                name.Margin = new Thickness(8,2,0,0);
                heading.Children.Add(name);
                if (host != null) heading.MouseLeftButtonDown += (sender,e) => host.MoveGroup(e, null);
                tools.Children.Add(heading);
                DockPanel.SetDock(tools,Dock.Top);
                panel.Children.Add(tools);

                var navigation = new DockPanel { Height = 39, Margin = new Thickness(10,0,10,0) };
                prev = NoteButton("\uE76B", "上一条便笺", delegate { host.MoveNote(-1); });
                next = NoteButton("\uE76C", "下一条便笺", delegate { host.MoveNote(1); });
                var edit = NoteButton("\uE70F", "打开便笺编辑器", delegate { host.EditNote(); });
                DockPanel.SetDock(edit, Dock.Right);
                navigation.Children.Add(edit);
                navigation.Children.Add(prev);
                position.TextAlignment = TextAlignment.Center;
                position.MinWidth = 56;
                navigation.Children.Add(position);
                navigation.Children.Add(next);
                navigation.Children.Add(new Border());
                DockPanel.SetDock(navigation, Dock.Bottom);
                panel.Children.Add(navigation);
                var sheet = new Grid { Height = 132, ClipToBounds = true };
                for (int i = 1; i <= 6; i++)
                    sheet.Children.Add(new Border { Height = 1, Background = Fixed(0x1b263135),
                        VerticalAlignment = V.Top, Margin = new Thickness(15, i * 22 - 1, 15, 0) });
                memo.Margin = new Thickness(15,0,15,0);
                memo.VerticalAlignment = V.Top;
                memo.TextWrapping = TextWrapping.Wrap;
                memo.TextTrimming = TextTrimming.CharacterEllipsis;
                memo.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                memo.LineHeight = 22;
                memo.MaxHeight = 132;
                sheet.Children.Add(memo);
                var body = ActionArea(sheet, "编辑便笺", delegate { host.EditNote(); });
                body.ToolTip = "点击编辑 · 自动保存到本机";
                panel.Children.Add(body);
                return panel;
            }

            internal void RefreshNote()
            {
                int count = p.Notes.Count;
                bool empty = string.IsNullOrWhiteSpace(p.CurrentNote);
                Set(memo, empty ? (count == 0 ? "点击新建第一条便笺" : "点击输入内容") : p.CurrentNote);
                memo.Foreground = empty ? Secondary : Ink;
                Set(position, count == 0 ? "—" : (p.NoteIndex + 1).ToString("00") + "  /  " + count.ToString("00"));
                remove.IsEnabled = count > 0;
                prev.IsEnabled = next.IsEnabled = count > 1;
            }
        }
    }
}
