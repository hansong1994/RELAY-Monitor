using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            // Coordinates are the tips of the posts on the terrain, in artwork units.
            // Each site reserves a 100x96 hit area including the application name.
            internal static Point[] Sites(int count){
                int[][] positions={
                    new[]{520,296,402,221,622,193,420,376,623,379},
                    new[]{520,274,400,204,629,192,374,339,661,320,515,397},
                    new[]{520,283,408,208,620,189,369,321,663,312,462,410,580,398},
                    new[]{520,274,403,215,634,212,370,339,664,324,457,437,582,428,520,160},
                    new[]{520,286,404,213,633,207,366,324,671,319,404,426,632,419,519,158,522,410},
                    new[]{519,250,402,199,635,204,356,301,684,305,382,410,659,411,519,144,465,354,574,353}
                };
                var xy=positions[Math.Max(5,Math.Min(count,10))-5];
                var sites=new Point[xy.Length/2];
                for(int i=0;i<sites.Length;i++)sites[i]=new Point(xy[2*i],xy[2*i+1]);
                return sites;
            }
            internal void DrawPieces(){
                pieces.Children.Clear();
                var prefs=host.p;
                bool auto=prefs.TerminalFrequent;
                var ids=auto?host.popular:new List<string>();
                var source=ids.Concat(prefs.MenuPins).Concat(new[]{"files","settings","tasks","windows","calc","notepad","pictures","audio","display","network"});
                var names=new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
                var entries=source.Where(k=>!string.IsNullOrEmpty(k)&&byId.ContainsKey(k)).Select(k=>byId[k])
                    .Where(e=>names.Add(e.Name)).Take(prefs.TerminalPieces).ToList();
                var sites=Sites(entries.Count);
                for(int k=0;k<entries.Count;k++){
                    var e=entries[k];
                    var b=Piece(e,k,auto&&ids.Contains(e.Id));
                    At(pieces,b,sites[k].X-50,sites[k].Y-66,100,96);
                }
                int known=entries.Count(e=>ids.Contains(e.Id));
                string label=auto&&known>0?"常用应用":"快捷应用";
                var legend=Row(Box(Yellow,null,10,3),Pad(T(label,12,White,true),7),Pad(T(entries.Count.ToString("00"),14,Yellow,true,Din),9),Pad(I("\uE713",12,White),12));
                var options=Keycap("地图棋子设置",legend,()=>PanelPage(16),137,26,B("#C4101417"));
                options.ToolTip=auto?(known==entries.Count?"按本机应用启动次数排列":"已匹配 "+known+" 个常用应用，剩余位置使用快捷入口"):"跟随右侧快捷访问顺序";
                At(pieces,options,451,469,137,26);
            }
            Button Piece(Entry entry,int rank,bool frequent){
                var body=new Grid{Width=100,Height=96,Background=Ghost};
                At(body,new Ellipse{Fill=B("#91121617")},36,61,30,11);
                At(body,new Ellipse{Stroke=White,StrokeThickness=1,Fill=B("#EF262824")},39,61,22,9);
                At(body,new Ellipse{Fill=Yellow},44,63,12,5);
                At(body,Box(Ink),47.5,42,5,23);
                At(body,Box(Yellow),49,44,2,21);
                var head=new Grid{Width=62,Height=55};
                var accent=rank==0?Yellow:White;
                const string outline="M 0,7 L 7,0 37,0 44,7 44,37 37,44 26,44 22,50 18,44 7,44 0,37 Z";
                var badge=At(head,new Path{Data=Geometry.Parse(outline),Fill=Ink,Stroke=accent,StrokeThickness=1.4,Stretch=Stretch.Fill},8,2,46,51);
                var tile=At(head,new Border{Background=rank==0?Yellow:Paper,CornerRadius=new CornerRadius(5)},12,6,38,36);
                var icon=EntryIcon(entry,26,Ink);icon.HorizontalAlignment=HorizontalAlignment.Center;icon.VerticalAlignment=VerticalAlignment.Center;
                tile.Child=icon;
                var numeral=Box(Dark,Center(T((rank+1).ToString("00"),10,Yellow,true,Mono)));
                At(head,numeral,44,0,18,14);
                head.Effect=new DropShadowEffect{ShadowDepth=2,BlurRadius=4,Opacity=.78};
                At(body,head,19,2,62,55);
                var word=Center(T(entry.Name,11.5,White,true));
                var name=new Border{Background=B("#EB14181B"),Child=word,Padding=new Thickness(6,0,6,0),HorizontalAlignment=HorizontalAlignment.Center,
                    MaxWidth=98,Height=20,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,74,0,0),CornerRadius=new CornerRadius(2)};
                Add(body,name);
                var btn=Keycap("地图应用 "+entry.Name,body,()=>Run(entry.Id),100,96);
                btn.Style=new Style(typeof(Button)){Setters={new Setter(TemplateProperty,TransparentButton()),new Setter(CursorProperty,Cursors.Hand)}};
                btn.ToolTip=entry.Name+"  ·  "+(frequent?"常用应用":"快捷入口");
                Action highlight=delegate{
                    bool active=btn.IsMouseOver||btn.IsKeyboardFocused;
                    head.RenderTransform=new TranslateTransform(0,active?-4:0);
                    name.Background=active?Yellow:B("#EB14181B");word.Foreground=active?Ink:White;
                    badge.Stroke=active?Yellow:accent;
                };
                btn.MouseEnter+=delegate{highlight();};btn.MouseLeave+=delegate{highlight();};
                btn.IsKeyboardFocusedChanged+=delegate{highlight();};
                return btn;
            }
        }
    }
}
