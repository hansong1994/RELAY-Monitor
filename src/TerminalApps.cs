using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            sealed class Entry {
                internal string Id,Name,Glyph,Group,Terms;
                internal Action Open;
                internal StartApp App;
            }
            readonly List<Entry> options=new List<Entry>();
            readonly Dictionary<string,Entry> byId=new Dictionary<string,Entry>();
            List<Entry> results=new List<Entry>();
            int cursorIndex,slot=-1;
            const int PageSize=15;
            bool editing,browse;
            Entry assign;

            void Put(string id,string title,string glyph,string words,Action open){
                var e=new Entry{Id=id,Name=title,Glyph=glyph,Group="系统功能",Terms=title+" "+id+" "+words,Open=open};
                options.Add(e);byId[id]=e;
            }
            static void Windows(string target){
                // Only fixed system routes supplied by Populate are accepted.
                string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string folder=Environment.GetFolderPath(Environment.SpecialFolder.System);
                if(target.StartsWith("ms-settings:",StringComparison.Ordinal))
                    Process.Start(new ProcessStartInfo(target){UseShellExecute=true});
                else if(target.EndsWith(".exe",StringComparison.Ordinal))
                    Process.Start(new ProcessStartInfo(System.IO.Path.Combine(folder,target)){UseShellExecute=true});
                else Process.Start(new ProcessStartInfo(System.IO.Path.Combine(windows,"explorer.exe"),target){UseShellExecute=true});
            }
            internal void Populate(){
                options.Clear();byId.Clear();
                Put("desktop","桌面","\uE770","zm 文件夹",()=>Windows("shell:Desktop"));
                Put("downloads","下载","\uE896","xz 文件夹",()=>Windows("shell:Downloads"));
                Put("docs","文档","\uE8A5","wd documents 文件夹",()=>Windows("shell:Personal"));
                Put("pictures","图片","\uEB9F","tp photos 文件夹",()=>Windows("shell:My Pictures"));
                Put("trash","回收站","\uE74D","hsz recycle bin",()=>Windows("shell:RecycleBinFolder"));
                Put("calc","计算器","\uE8EF","jsq calculator",()=>Windows("calc.exe"));
                Put("notepad","记事本","\uE70B","jsb note",()=>Windows("notepad.exe"));
                Put("tasks","任务管理器","\uE9D9","rwglq task manager taskmgr 进程",()=>Windows("taskmgr.exe"));
                Put("audio","声音","\uE767","sy yl 音量 扬声器 volume sound",()=>Windows("ms-settings:sound"));
                Put("network","网络","\uE701","wl wifi 无线 wlan 以太网",()=>Windows("ms-settings:network-status"));
                Put("pc","此电脑","\uE7F8","cdn 我的电脑 磁盘 驱动器 computer",()=>Windows("shell:MyComputerFolder"));
                Put("files","文件资源管理器","\uE8B7","explorer wjzyglq zyglq 文件夹",()=>Windows(""));
                Put("windows","系统设置","\uE713","设置 xtsz sz settings",()=>Windows("ms-settings:"));
                Put("display","显示设置","\uE7F4","屏幕 分辨率 xssz",()=>Windows("ms-settings:display"));
                Put("storage","存储设置","\uEDA2","空间 ccsz 硬盘",()=>Windows("ms-settings:storagesense"));
                Put("power","电源与电池","\uE7E8","电量 dy 电源设置 battery",()=>Windows("ms-settings:powersleep"));
                Put("bluetooth","蓝牙","\uE702","ly 设备",()=>Windows("ms-settings:bluetooth"));
                Put("music","音乐","\uE8D6","yy 文件夹",()=>Windows("shell:My Music"));
                Put("videos","视频","\uE714","sp 文件夹",()=>Windows("shell:My Video"));
                Put("monitor","性能总览","\uE9D2","relay xnzl cpu gpu ram 监控",delegate{host.Reveal();host.Navigate(0);});
                Put("settings","RELAY 设置","\uE713","界标 设置中心 任务栏 灵动岛 桌面工具",delegate{host.Reveal();host.Navigate(5);});
                if(host.catalog!=null)foreach(var app in host.catalog){
                    var e=new Entry{Id=app.Id,Name=app.Name,Terms=app.Keywords,Group=app.Group,Glyph="\uECAA",App=app,Open=app.Launch};
                    options.Add(e);byId[e.Id]=e;
                }
                DrawPieces();Display();
            }
            void Run(string id){
                Entry e;if(!byId.TryGetValue(id,out e))return;
                Go(delegate{
                    e.Open();
                    if(e.App!=null)host.RecordLaunch(e.Id);
                });
            }
            FrameworkElement EntryIcon(Entry e,int size,Brush ink){
                var mark=Center(I(e.Glyph,size,ink));
                if(e.App==null)return mark;
                var box=Box(Ghost,mark,size,size);
                RenderOptions.SetBitmapScalingMode(box,BitmapScalingMode.HighQuality);
                host.ResolveIcon(box,e.App);return box;
            }
            void Pin(int index,string id){
                int former=host.p.MenuPins.IndexOf(id);
                if(former>=0&&id.Length>0)host.p.MenuPins[former]=host.p.MenuPins[index];
                host.p.MenuPins[index]=id;host.Changed();DrawPieces();
            }
            void ResetPins(){
                host.p.MenuPins=Prefs.DefaultPins();
                host.Changed();DrawPieces();Back();
            }
            void Back(){
                browse=editing=false;assign=null;slot=-1;cursorIndex=0;
                search.Clear();Display();FocusSearch();
            }
            void Browse(int position){
                editing=false;assign=null;slot=position;browse=true;cursorIndex=0;Display();FocusSearch();
            }
            void ChangePin(Entry item){
                if(slot>=0){Pin(slot,item.Id);Back();return;}
                int index=host.p.MenuPins.IndexOf(item.Id);
                if(index>=0){Pin(index,"");Display();FocusSearch();return;}
                index=host.p.MenuPins.IndexOf("");
                if(index>=0){Pin(index,item.Id);Back();return;}
                Back();assign=item;Display();
            }
            void Tile(int i,Entry item){
                if(assign!=null){Pin(i,assign.Id);Back();}
                else if(editing||item==null)Browse(i);
                else Run(item.Id);
            }
            internal void EditPins(){editing=true;Display();FocusSearch();}
            void Pinned(){
                if(orbit){BuildRail();return;}
                pins.Children.Clear();
                var head=GridOf("32 * 29");head.Width=211;head.Height=48;
                bool picking=assign!=null;
                Add(head,Center(I(picking?"\uE8BB":editing?"\uE73E":"\uE840",16,Yellow)));
                Add(head,T(picking?"选择替换位置":editing?"点选入口更换":"快捷访问",15,White,true),1);
                Add(head,I(picking?"\uE711":editing?"\uE73E":"\uE70F",15,White),2);
                var title=new Grid{Width=216,Height=53,ClipToBounds=true};
                Add(title,Box(host.artwork.Cover()));Add(title,Box(Ramp("#FE101216","#56111314",1)));Add(title,head);
                var banner=Keycap(editing||picking?"结束编辑":"编辑快捷访问",title,delegate{
                    if(picking||editing)Back();
                    else{editing=true;Display();FocusSearch();}
                },216,53);
                banner.BorderBrush=editing||picking?Yellow:Mist;banner.BorderThickness=new Thickness(0,0,0,2);
                banner.ToolTip=picking?"将「"+assign.Name+"」固定到下方任一位置":editing?"完成编辑":"编辑快捷访问";
                At(pins,banner,744,77,216,53);Angle(banner,9);Angle(head,-9);
                for(int i=0;i<10;i++){
                    int index=i,n=i/2;
                    string id=host.p.MenuPins[i];
                    Entry e;byId.TryGetValue(id,out e);
                    string label=e!=null?e.Name:id==""?"添加":host.scanning?"读取中":"重新选择";
                    var content=GridOf("*","39 22");content.Width=94;content.Height=61;
                    var center=e==null?Center(I(id==""?"\uE710":"\uE8B7",23,Ink)):EntryIcon(e,26,Ink);
                    Add(content,center);
                    Add(content,Pad(Center(T(label,13,Ink,true)),1,0,1,2),0,1);
                    var face=Box(e==null?B("#9AE6E7E4"):Milk,content);face.CornerRadius=new CornerRadius(4);
                    var line=new Border{BorderThickness=new Thickness(1),Padding=new Thickness(2),CornerRadius=new CornerRadius(6),BorderBrush=editing||picking?Yellow:Mist,Child=face};
                    var b=Keycap((editing?"更换":"")+label,line,()=>Tile(index,e),100,67);
                    b.ToolTip=label+(picking?"  ·  替换为 "+assign.Name:editing?"  ·  点击更换":"  ·  右键更换");
                    
                    b.MouseRightButtonUp+=(s,a)=>{a.Handled=true;Browse(index);};
                    b.MouseEnter+=delegate{face.Background=Yellow;};
                    b.MouseLeave+=delegate{face.Background=e==null?B("#9AE6E7E4"):Milk;};
                    var tile=new Grid();Add(tile,b);
                    if(editing&&id!=""){
                        var remove=Keycap("移除"+label,I("\uE711",10,White),delegate{Pin(index,"");Display();},20,20,Dark);
                        At(tile,remove,80,0,20,20);remove.ToolTip="从快捷访问移除";
                    }
                    double skew=new[]{14d,7,0,-6,-15}[n];
                    At(pins,tile,new[]{778,797,804,797,779}[n]+(i%2)*107,138+n*74,100,67);
                    Angle(tile,skew);Angle(content,-skew);
                }
                if(picking||editing){
                    var callout=picking?"将「"+assign.Name+"」固定到右侧所选位置":"点选右侧入口更换，或点 × 移除";
                    At(pins,Box(Yellow,Pad(Center(T(callout,14,Ink,true)),12,0,12)),331,279,378,36);
                    if(editing)At(pins,Keycap("恢复默认入口",T("恢复默认入口",13,White,true),ResetPins,126,35,Shade),636,535,126,35);
                }
            }
            void Display(){
                bool listing=browse||search.Text.Trim().Length>0;
                if(orbit)OrbitListing(listing);
                mapArt.Visibility=home.Visibility=listing?Visibility.Collapsed:Visibility.Visible;
                listShade.Visibility=drawer.Visibility=listing?Visibility.Visible:Visibility.Collapsed;
                if(!listing){
                    drawer.Children.Clear();
                    if(editing||assign!=null)pieces.BeginAnimation(OpacityProperty,null);
                    pieces.Opacity=assign!=null||editing?.2:1;
                    pieces.IsEnabled=pieces.IsHitTestVisible=assign==null&&!editing;
                    Pinned();return;
                }
                var words=search.Text.Trim().Split(new[]{' ','　','\t'},StringSplitOptions.RemoveEmptyEntries);
                var found=options.Where(e=>words.All(w=>e.Terms.IndexOf(w,StringComparison.CurrentCultureIgnoreCase)>=0));
                if(words.Length==0&&slot<0)found=found.OrderByDescending(e=>e.App!=null);
                else if(words.Length!=0)found=found.OrderByDescending(e=>e.Name.StartsWith(words[0],StringComparison.CurrentCultureIgnoreCase));
                results=found.ToList();ListPage();
            }
            void Move(int step){cursorIndex=Math.Max(0,Math.Min(results.Count-1,cursorIndex+step));ListPage();FocusSearch();}
            void ListPage(){
                drawer.Children.Clear();
                int total=results.Count;
                cursorIndex=Math.Max(0,Math.Min(total-1,cursorIndex));
                int pageNum=cursorIndex/PageSize;
                int pages=Math.Max(1,(total+PageSize-1)/PageSize);
                At(drawer,Keycap("返回主页",Row(I("\uE72B",16,Ink),Pad(T("返回",14,Ink,true),9)),Back,91,36,Yellow),30,95,91,36);
                string heading=slot>=0?"选择固定到第 "+(slot+1)+" 格的项目":search.Text.Trim()==""?"全部应用与系统功能":"搜索结果";
                At(drawer,T(heading,18,White,true),140,94,330,37);
                At(drawer,T(host.scanning?"正在读取应用…":host.catalog==null?"应用列表不可用":"共 "+total+" 项",13,Grey),477,96,220,34);
                var prior=Keycap("上一页",I("\uE76B",14,White),()=>Move(-PageSize),38,32,B("#35FFFFFF"));
                var next=Keycap("下一页",I("\uE76C",14,White),()=>Move(PageSize),38,32,B("#35FFFFFF"));
                prior.IsEnabled=pageNum>0;next.IsEnabled=pageNum+1<pages;
                At(drawer,prior,836,97,38,32);At(drawer,next,971,97,38,32);
                At(drawer,Center(T((pageNum+1).ToString("00")+" / "+pages.ToString("00"),15,White,true,Mono)),877,95,91,36);
                if(total==0)At(drawer,Center(T(host.scanning?"正在读取应用列表…":"没有匹配项，试试应用名或拼音首字母",17,Paper)),160,263,720,66);
                for(int i=0;i<PageSize&&i+pageNum*PageSize<total;i++){
                    int position=pageNum*PageSize+i;
                    Entry e=results[position];
                    bool selected=position==cursorIndex;
                    bool fixedHere=host.p.MenuPins.Contains(e.Id);
                    var tile=GridOf("273 45");
                    tile.Background=selected?Milk:B("#BB30353A");
                    var item=GridOf("64 *");item.Width=273;
                    var icon=EntryIcon(e,30,selected?Ink:Paper);icon.HorizontalAlignment=H.Center;
                    Add(item,icon);
                    var info=GridOf("*","25 20");info.VerticalAlignment=V.Center;
                    Add(info,T(e.Name,15,selected?Ink:White,true));Add(info,T(e.Group,12,selected?Muted:Grey),0,1);Add(item,info,1);
                    var run=Keycap(e.Name,item,delegate{if(slot>=0)ChangePin(e);else Run(e.Id);},273,71);
                    run.ToolTip=e.Name;run.BorderThickness=new Thickness(4,0,0,0);run.BorderBrush=selected?Yellow:Ghost;
                    Add(tile,run);
                    var pin=Keycap((fixedHere&&slot<0?"取消固定":"固定到快捷访问")+e.Name,Center(I(fixedHere?"\uE841":"\uE840",16,selected?Ink:fixedHere?Yellow:White)),()=>ChangePin(e),45,71);
                    pin.ToolTip=fixedHere&&slot<0?"取消固定":"固定到快捷访问";Add(tile,pin,1);
                    At(drawer,tile,30+(i%3)*331,150+(i/3)*80,318,71);
                }
                At(drawer,T("方向键选择     /     Enter "+(slot>=0?"固定":"打开")+"     /     滚轮翻页     /     Esc 返回",13,Paper),31,553,547,31);
                var end=Row(I("\uE840",15,Yellow),Pad(T("固定到快捷访问",13,White),9));
                At(drawer,end,886,553,139,31);
                UpdateContrast(drawer);
            }
            protected override void OnMouseWheel(MouseWheelEventArgs e){
                base.OnMouseWheel(e);
                if(drawer.IsVisible&&e.Delta!=0){
                    bool back=e.Delta>0;int start=cursorIndex/PageSize*PageSize;
                    if(back?start>0:start+PageSize<results.Count)Move(back?-PageSize:PageSize);
                    e.Handled=true;
                }
            }
            void Keys(object sender,KeyEventArgs e){
                if(collapsing){e.Handled=true;return;}
                if(flyout!=null){FlyoutKeys(e);return;}
                if(e.Key==Key.Escape){
                    if(drawer.IsVisible||editing||assign!=null||search.Text.Length>0)Back();else CollapseMenu();
                }else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){FocusSearch();search.SelectAll();}
                else if(!drawer.IsVisible||!search.IsKeyboardFocused)return;
                else if(e.Key==Key.Down)Move(3);
                else if(e.Key==Key.Up)Move(-3);
                else if(e.Key==Key.Right&&(search.Text.Length==0||search.CaretIndex==search.Text.Length))Move(1);
                else if(e.Key==Key.Left&&(search.Text.Length==0||cursorIndex>0))Move(-1);
                else if(e.Key==Key.PageUp){if(cursorIndex>=PageSize)Move(-PageSize);}
                else if(e.Key==Key.PageDown){if((cursorIndex/PageSize+1)*PageSize<results.Count)Move(PageSize);}
                else if(e.Key==Key.Enter&&results.Count>0){
                    Entry e0=results[cursorIndex];
                    if(slot>=0)ChangePin(e0);else Run(e0.Id);
                }else return;
                e.Handled=true;
            }
        }
    }
}
