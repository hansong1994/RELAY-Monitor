using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Relay
{
    internal sealed partial class Mini
    {
        // Same vector composition in the live window and both settings previews.
        // Keep a separate width cache for each view, independent of the taskbar.
        internal sealed class CompactBand : Grid
        {
            internal const int BandHeight = 46;
            private readonly Border survey = new Border();
            private readonly Image readings = new Image { Stretch = Stretch.Fill };
            private readonly Dictionary<string,double> widths = new Dictionary<string,double>();
            private List<KeyValuePair<string,string>> previous;
            private double scale;
            private int opacity, page, pages = 1;

            internal CompactBand()
            {
                Height = BandHeight;
                Background = Brushes.Transparent;
                ClipToBounds = true;
                Children.Add(survey);
                Children.Add(readings);
            }

            internal int Refresh(List<KeyValuePair<string,string>> items, Prefs prefs, int requested)
            {
                // Use the narrow contour map behind the lettering, including
                // when the desktop compositor falls back to solid colours.
                survey.Background = Contours.TaskbarTexture;
                survey.Opacity = SystemParameters.HighContrast ? 0 : prefs.MapDensity * .01;
                int alpha = SystemParameters.HighContrast ? 100 :
                    Math.Min(68, (100 - prefs.WidgetTransparency) * 3 / 2);
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                if (scale != dpi || previous == null ||
                    !items.Select(x=>x.Key).SequenceEqual(previous.Select(x=>x.Key)))
                    widths.Clear();
                else if (opacity == alpha && page == requested && previous.SequenceEqual(items))
                    return pages;

                scale = dpi;
                opacity = alpha;
                previous = new List<KeyValuePair<string,string>>(items);
                var strip = new CompactMetrics(items, true, opacity, scale, widths);
                pages = strip.Pages(ArtWidth);
                page = Math.Min(pages - 1, Math.Max(0, requested));
                readings.Source = items.Count == 0 ? null : strip.Render(ArtWidth, BandHeight, page);
                string label = string.Join("，",items.Select(x=>x.Key+" "+x.Value));
                AutomationProperties.SetName(readings,label);
                string position = pages > 1 ? string.Format("第 {0} / {1} 页",page+1,pages) : "";
                AutomationProperties.SetItemStatus(readings,position);
                ToolTip = pages > 1 ? position+"　·　每 6 秒翻页，悬停暂停，滚轮切换" : null;
                return pages;
            }
        }
    }
}
