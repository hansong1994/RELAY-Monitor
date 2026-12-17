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
                var sites=orbit?OrbitSites(entries.Count):Sites(entries.Count);
                for(int k=0;k<entries.Count;k++){
                    var e=entries[k];
                    bool frequent=auto&&ids.Contains(e.Id);
                    if(orbit)At(pieces,OrbitPin(e,k,frequent),sites[k].X-46,sites[k].Y-59,92,83);
                    else At(pieces,Piece(e,k,frequent),sites[k].X-50,sites[k].Y-66,100,96);
                }
                int known=entries.Count(e=>ids.Contains(e.Id));
                string label=auto&&known>0?"常用应用":"快捷应用";
                var legend=Row(Box(Yellow,null,10,3),Pad(T(label,12,White,true),7),Pad(T(entries.Count.ToString("00"),14,Yellow,true,Din),9),Pad(I("\uE713",12,White),12));
                var options=Keycap("地图棋子设置",legend,()=>PanelPage(16),137,26,B("#C4101417"));
                options.ToolTip=auto?(known==entries.Count?"按本机应用启动次数排列":"已匹配 "+known+" 个常用应用，剩余位置使用快捷入口"):"跟随右侧快捷访问顺序";
                if(orbit){
                    var strip=GridOf("27 68 8 31 22");
                    Add(strip,Center(I("\uE7C1",15,White)));
                    Add(strip,T(label,13,White,true),1);
                    Add(strip,Stripes(9,9,Mist),2);
                    Add(strip,Center(T(entries.Count.ToString("00"),20,White,true,Din)),3);
                    Add(strip,Center(I("\uE946",13,Paper)),4);
                    var plate=new Border{Background=B("#EF0D1113"),CornerRadius=new CornerRadius(15),
                        BorderBrush=B("#6574817B"),BorderThickness=new Thickness(1),Child=strip,Width=163,Height=27};
                    options.Template=TransparentButton();options.Content=plate;
                    options.MouseEnter+=delegate{plate.BorderBrush=Yellow;};
                    options.MouseLeave+=delegate{plate.BorderBrush=Mist;};
                    At(pieces,options,239,418,163,27);
                }else At(pieces,options,451,469,137,26);
            }
            // Keep the hit targets on the 2D overlay so focus, tooltips and
            // launch clicks remain stable while the terrain tilts beneath it.
            internal static Point[] OrbitSites(int count){
                var rows=new[]{
                    new[]{2,1,2},new[]{2,2,2},new[]{2,3,2},
                    new[]{3,2,3},new[]{3,3,3},new[]{3,4,3}
                }[Math.Max(5,Math.Min(count,10))-5];
                var sites=new List<Point>();
                for(int row=0;row<3;row++){
                    int n=rows[row];
                    double pitch=n==4?110:n==3?120:177;
                    for(int i=0;i<n;i++){
                        double u=i-(n-1)*.5;
                        double y=278+(row-1)*103;
                        if(n==3)y+=(row==2?-1:1)*(Math.Abs(u)*13-7);
                        else y+=i%2==0?4:-4;
                        sites.Add(new Point(HubX+u*pitch,y));
                    }
                }
                return sites.OrderBy(s=>(s-new Point(HubX,278)).LengthSquared).ToArray();
            }
            Button OrbitPin(Entry entry,int rank,bool frequent){
                var body=new Grid{Width=92,Height=83,Background=Ghost};
                At(body,new Ellipse{Fill=B("#B3070C0C"),Stroke=Paper,StrokeThickness=.85},32,54,28,10);
                At(body,new Ellipse{Fill=Yellow},39,56,14,5);
                At(body,Box(Ink),43,33,6,26);
                At(body,Box(Yellow),45,35,2,24);
                var badge=new Grid{Width=58,Height=50};
                var baseColor=rank==0?Yellow:Paper;
                const string shape="M0 5L5 0H40V35L35 40H24L20 46 16 40H0Z";
                At(badge,new Path{Data=Geometry.Parse(shape),Fill=Ink,Stretch=Stretch.Fill},7,2,44,48);
                var accent=At(badge,new Path{Data=Geometry.Parse(shape),Fill=baseColor,Stretch=Stretch.Fill},9,4,40,44);
                var icon=EntryIcon(entry,26,Ink);
                At(badge,icon,16,10,26,26);
                At(badge,Box(Ink,Center(T((rank+1).ToString("00"),10,Yellow,true,Mono))),42,0,16,13);
                badge.Effect=new DropShadowEffect{Color=Colors.Black,BlurRadius=5,ShadowDepth=3,Opacity=.73};
                At(body,badge,17,0,58,50);
                var label=Center(T(entry.Name,12,White,true));
                var name=Add(body,new Border{Background=B("#F00A0F11"),Child=label,CornerRadius=new CornerRadius(2),
                    Padding=new Thickness(6,0,6,0),MaxWidth=92,Height=19,Margin=new Thickness(0,64,0,0),
                    VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center});
                var key=Keycap("地图应用 "+entry.Name,body,()=>Run(entry.Id),92,83);
                key.Template=TransparentButton();
                key.ToolTip=entry.Name+"  ·  "+(frequent?"常用应用":"快捷入口");
                var lift=new TranslateTransform();
                badge.RenderTransform=lift;
                Action highlight=delegate{
                    bool on=key.IsKeyboardFocused||key.IsMouseOver;
                    name.Background=on?Yellow:B("#F00A0F11");
                    label.Foreground=on?Ink:White;
                    accent.Fill=on?Yellow:baseColor;
                    if(Motion)lift.BeginAnimation(TranslateTransform.YProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(on?-5:0,TimeSpan.FromMilliseconds(100)));
                };
                key.MouseEnter+=delegate{highlight();};key.MouseLeave+=delegate{highlight();};
                key.IsKeyboardFocusedChanged+=delegate{highlight();};
                return key;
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
