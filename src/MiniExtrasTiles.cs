using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace Relay
{
    internal sealed partial class Mini
    {
        // The preview and the floating strip use the same tiles. The preview
        // has no host, click handlers, window handles or timers of its own.
        internal sealed class ExtraTiles : StackPanel
        {
            internal const int TileWidth = 176;
            const int ClockHeight = 82, DateHeight = 66, WeatherHeight = 74, NoteHeight = 105;
            readonly Prefs p;
            readonly Mini host;
            internal readonly SolidColorBrush Tint = new SolidColorBrush();
            static readonly Brush Secondary = Fixed(0xff474d50);
            readonly TextBlock time = Label("", 39, Brushes.White, Din, true);
            readonly TextBlock seconds = Label("", 22, Gold, Din, true);
            readonly TextBlock date = Label("", 27, Ink, Din, true);
            readonly TextBlock year = Label("", 12, Secondary, Din, true);
            readonly TextBlock weekday = Label("", 14, Ink, Ya, true);
            readonly TextBlock city = Label("", 14, Ink, Ya, true);
            readonly Canvas location = new Canvas {
                Width = 13, Height = 16, VerticalAlignment = V.Center, Margin = new Thickness(0, 1, 5, 0)
            };
            readonly TextBlock condition = Label("", 18, Ink, Ya, true);
            readonly TextBlock memo = Label("", 13, Ink, Ya, false);
            readonly Border sky = new Border { Width = 29, Height = 29, Margin = new Thickness(6, 0, 0, 0) };
            readonly FrameworkElement clockCard, dateCard, weatherCard, noteCard;

            internal static int BlockHeight(Prefs p)
            {
                return (p.MiniClock ? ClockHeight : 0) + (p.MiniDate ? DateHeight : 0)
                    + (p.MiniWeather ? WeatherHeight : 0) + (p.MiniNote ? NoteHeight : 0);
            }

            internal ExtraTiles(Prefs settings, Mini owner)
            {
                p = settings;
                host = owner;
                Width = TileWidth;
                Background = Tint;
                ClipToBounds = true;
                TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
                clockCard = Clock();
                dateCard = Calendar();
                weatherCard = Card(Forecast(), WeatherHeight, "天气设置", delegate {
                    if (host != null && host.OpenWeather != null) host.OpenWeather();
                });
                noteCard = Card(Notes(), NoteHeight, "编辑便笺", delegate {
                    if (host != null) host.EditNote();
                });
                noteCard.ToolTip = "编辑便笺 · 自动保存到本机";
                Children.Add(clockCard);
                Children.Add(dateCard);
                Children.Add(weatherCard);
                Children.Add(noteCard);
                if (owner != null)
                {
                    clockCard.MouseLeftButtonDown += (sender,e) => host.MoveGroup(e, null);
                    dateCard.MouseLeftButtonDown += (sender,e) => host.MoveGroup(e, null);
                }
                else IsHitTestVisible = false;
            }

            internal void Configure(Color color)
            {
                Tint.Color = color;
                Tint.Opacity = .98 - .0055 * p.WidgetTransparency;
                Height = BlockHeight(p);
                Visibility = Height > 0 ? Visibility.Visible : Visibility.Collapsed;
                clockCard.Visibility = p.MiniClock ? Visibility.Visible : Visibility.Collapsed;
                dateCard.Visibility = p.MiniDate ? Visibility.Visible : Visibility.Collapsed;
                weatherCard.Visibility = p.MiniWeather ? Visibility.Visible : Visibility.Collapsed;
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
                    Set(date, now.ToString("MM.dd", CultureInfo.InvariantCulture));
                    Set(year, now.Year.ToString(CultureInfo.InvariantCulture));
                    Set(weekday, "星期" + "日一二三四五六"[(int)now.DayOfWeek]);
                }
                if (p.MiniWeather)
                {
                    string place = Weather.City, report = Weather.ShortText, tip = Weather.Tooltip;
                    if (String.IsNullOrWhiteSpace(report)) report = "天气未设置";
                    bool hasPlace = !String.IsNullOrWhiteSpace(place);
                    location.Visibility = hasPlace ? Visibility.Visible : Visibility.Collapsed;
                    city.Foreground = hasPlace ? Ink : Secondary;
                    Set(city, hasPlace ? place.Trim().Replace('\r', ' ').Replace('\n', ' ') : "天气");
                    if (condition.Text != report)
                    {
                        condition.Text = report;
                        sky.Child = WeatherIcon(report);
                    }
                    tip = String.IsNullOrWhiteSpace(tip) ? "点击设置天气" : tip;
                    if (!Equals(weatherCard.ToolTip, tip)) weatherCard.ToolTip = tip;
                }
                if (p.MiniNote) RefreshNote();
            }

            internal void RefreshNote()
            {
                bool empty = String.IsNullOrWhiteSpace(p.NoteText);
                Set(memo, empty ? "点击添加便笺" : p.NoteText);
                memo.Foreground = empty ? Secondary : Ink;
            }

            static Grid Pair(UIElement left, UIElement right)
            {
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(right, 1);
                grid.Children.Add(left);
                grid.Children.Add(right);
                return grid;
            }

            static Viewbox Fit(UIElement item)
            {
                return new Viewbox { Child = item, Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = H.Left };
            }

            FrameworkElement Card(UIElement content, int height, string name, Action click = null)
            {
                var block = new Border { Background = Fixed(0x34ffffff), BorderBrush = Line,
                    BorderThickness = new Thickness(0, 0, 0, 1), Height = height,
                    Padding = new Thickness(14, 0, 14, 0), Child = content };
                FrameworkElement card = block;
                if (click != null && host != null)
                {
                    var button = new Button { Content = block, Focusable = false, Padding = new Thickness(0),
                        Height = height, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                        HorizontalContentAlignment = H.Stretch, VerticalContentAlignment = V.Stretch };
                    button.Click += delegate { click(); };
                    card = button;
                }
                AutomationProperties.SetName(card, name);
                return card;
            }

            FrameworkElement Clock()
            {
                var column = new StackPanel { VerticalAlignment = V.Center };
                var title = new StackPanel { Orientation = Orientation.Horizontal };
                title.Children.Add(new Border { Width = 7, Height = 7, Background = Gold, Margin = new Thickness(0, 1, 7, 0) });
                title.Children.Add(Label("本地时间", 12, Brushes.White, Ya, true));
                column.Children.Add(Pair(title, Label("24H", 12, Fixed(0xffc1c6c7), Din, true)));
                seconds.VerticalAlignment = V.Bottom;
                seconds.Margin = new Thickness(5, 0, 0, 4);
                var digits = Pair(Fit(time), seconds);
                digits.Height = 44;
                digits.Margin = new Thickness(0, 3, 0, 0);
                column.Children.Add(digits);
                var block = new Border { Background = Fixed(0xe51b1e20), Height = ClockHeight,
                    Padding = new Thickness(14, 0, 14, 0), Child = column };
                AutomationProperties.SetName(block, "时间");
                return block;
            }

            FrameworkElement Calendar()
            {
                var detail = new StackPanel { VerticalAlignment = V.Center };
                year.HorizontalAlignment = H.Right;
                detail.Children.Add(year);
                detail.Children.Add(weekday);
                return Card(Pair(Fit(date), detail), DateHeight, "日期");
            }

            FrameworkElement Forecast()
            {
                location.Children.Add(new System.Windows.Shapes.Path {
                    Fill = Ink, Data = Geometry.Parse(
                        "M6.5,15.5 C5,14 0.5,9.9 0.5,6.5 A6,6 0 1 1 12.5,6.5 C12.5,9.9 8,14 6.5,15.5 Z")
                });
                location.Children.Add(new System.Windows.Shapes.Ellipse {
                    Fill = Gold, Width = 5, Height = 5, Margin = new Thickness(4, 4, 0, 0)
                });
                // Only the location line is trimmed. The temperature keeps the
                // full width of its own row and the tooltip retains the full name.
                var place = new DockPanel { Margin = new Thickness(0, 0, 4, 0) };
                place.Children.Add(location);
                city.TextWrapping = TextWrapping.NoWrap;
                city.TextTrimming = TextTrimming.CharacterEllipsis;
                place.Children.Add(city);
                var column = new StackPanel { VerticalAlignment = V.Center };
                var title = Pair(place, Label("\uE76C", 10, Secondary, Icons, false));
                title.Margin = new Thickness(0, 0, 0, 4);
                column.Children.Add(title);
                column.Children.Add(Pair(Fit(condition), sky));
                return column;
            }

            static UIElement WeatherIcon(string report)
            {
                bool sun = report.Contains("晴"), rain = report.Contains("雨") || report.Contains("雷");
                bool cold = report.Contains("雪") || report.Contains("冰");
                bool cloud = rain || cold || report.Contains("云") || report.Contains("阴") || report.Contains("雾");
                if (!sun && !cloud) return Label("\uE713", 20, Secondary, Icons, false);
                var icon = new Canvas { Width = 29, Height = 29 };
                if (sun || report.Contains("云"))
                {
                    var disk = new System.Windows.Shapes.Ellipse { Width = 16, Height = 16, Fill = Gold,
                        Stroke = Ink, StrokeThickness = 1.7 };
                    Canvas.SetLeft(disk, 6);
                    Canvas.SetTop(disk, cloud ? 1 : 6);
                    icon.Children.Add(disk);
                    if (!cloud) icon.Children.Add(new System.Windows.Shapes.Path {
                        Stroke = Ink, StrokeThickness = 1.7, Data = Geometry.Parse(
                        "M14,0V4 M14,24V28 M0,14H4 M24,14H28 M4,4L7,7 M21,21L24,24 M4,24L7,21 M21,7L24,4") });
                }
                if (cloud)
                {
                    var path = new System.Windows.Shapes.Path { Fill = Fixed(0xfffafbfb), Stroke = Ink, StrokeThickness = 1.7,
                        Data = Geometry.Parse("M7,20 C0,20 0,10 7,10 A8,8 0 0 1 22,11 C29,11 29,20 22,20 Z") };
                    Canvas.SetTop(path, rain || cold ? -1 : 3);
                    icon.Children.Add(path);
                    if (rain || cold) icon.Children.Add(new System.Windows.Shapes.Path { Stroke = Ink, StrokeThickness = 2,
                        Data = Geometry.Parse(cold ? "M7,23V26 M14,25V28 M21,23V26" : "M9,22L6,27 M16,22L13,27 M23,22L20,27") });
                }
                return icon;
            }

            FrameworkElement Notes()
            {
                var column = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                var title = new StackPanel { Orientation = Orientation.Horizontal };
                title.Children.Add(new Border { Width = 3, Height = 14, Background = Gold, Margin = new Thickness(0, 0, 7, 0) });
                title.Children.Add(Label("便笺", 14, Ink, Ya, true));
                column.Children.Add(Pair(title, Label("\uE70F", 13, Secondary, Icons, false)));
                memo.Margin = new Thickness(0, 5, 0, 0);
                memo.TextWrapping = TextWrapping.Wrap;
                memo.TextTrimming = TextTrimming.CharacterEllipsis;
                memo.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                memo.LineHeight = 19;
                memo.MaxHeight = 57;
                column.Children.Add(memo);
                return column;
            }
        }
    }
}
