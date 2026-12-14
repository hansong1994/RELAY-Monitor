using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        FrameworkElement AvatarPage(){
            PaintAvatar();
            var wrap=Pad(Stack(),24,0,24,6);
            var auto=Switch("自动更新角色头像",p.AutoAvatars,v=>{
                p.AutoAvatars=v;Changed();avatarProblem=avatarResult=null;
                if(!v)StopAvatars();else CheckAvatars(false);
                RefreshUI();
            });
            auto.ToolTip="每 6 小时检查官网干员名单，新增头像不会替换当前选择。";
            var sync=ActionBtn("\uE72C","立即更新",()=>CheckAvatars(true));
            AutomationProperties.SetName(sync,"立即更新头像");
            var toolbar=Row(T("自动更新",13,Ink,true),Pad(auto,10,0,16),sync,Pad(BackButton(avatarReturn),8));
            var titleBar=PageHeading("灵动岛头像","PORTRAITS",toolbar);titleBar.Height=63;Add(wrap,titleBar);

            Add(wrap,Pad(ShuffleOptions(),0,0,0,10));
            var grid=GridOf("318 14 *");Add(wrap,grid);
            var left=Stack();
            var stage=GridOf("*");stage.Height=316;stage.ClipToBounds=true;
            var art=Box(artwork.Cover(false,true));art.Margin=new Thickness(-22);
            art.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=16};
            Add(stage,art);
            Add(stage,Box(new LinearGradientBrush(Color.FromArgb(168,24,29,32),Color.FromArgb(233,24,26,28),90)));
            Add(stage,new Contours{Opacity=.45});
            var labelMode=T("当前头像",12,White,true);
            var hot=Row(Box(Yellow,null,7,7),Pad(labelMode,7));
            hot.HorizontalAlignment=H.Left;hot.VerticalAlignment=V.Top;Add(stage,Pad(hot,16,14));
            var type=T("",11,B("#D8FFFFFF"),true,Mono);type.HorizontalAlignment=H.Right;type.VerticalAlignment=V.Top;
            Add(stage,Pad(type,0,15,16));
            var name=T("",19,White,true);name.HorizontalAlignment=H.Center;name.MaxWidth=280;name.TextTrimming=TextTrimming.CharacterEllipsis;
            var en=T("",12,B("#B8FFFFFF"),true,Mono);en.HorizontalAlignment=H.Center;
            var avatar=FaceTile(avatarInk,148);
            var edit=new Border{Child=avatar,Width=158,Height=158,HorizontalAlignment=H.Center,
                BorderBrush=Yellow,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(80),
                Background=B("#CD292C2F"),Cursor=Cursors.SizeAll,ToolTip="拖动调整头像位置，滚轮缩放，双击重置"};
            var head=Stack();head.HorizontalAlignment=H.Center;head.VerticalAlignment=V.Top;
            Add(head,edit);Add(head,Pad(name,0,10));Add(head,Pad(en,0,2));
            Add(stage,Pad(head,0,35));
            islandPreview=new IslandFace();islandPreview.Surface.Preview(art);
            var badge=new Viewbox{Child=islandPreview,Width=282,Height=33,Stretch=Stretch.Uniform,HorizontalAlignment=H.Center,VerticalAlignment=V.Bottom};
            Add(stage,Pad(badge,0,0,0,16));
            Add(left,stage);
            var tools=Stack();
            var remove=Btn("移除副本",()=>RemoveAvatar(avatarKey),Ghost,AlarmRed,29,6,12);
            var reset=Btn("重置位置",delegate{},White,Ink,28,10,12);
            Add(tools,Topline("头像取景","CROP",reset));
            bool setting=false;
            var scale=Slide(avatarCrop==null?100:avatarCrop.Zoom,100,400,5," %",v=>{
                if(setting||avatarCrop==null)return;avatarCrop.Zoom=v;FrameAvatar();
            },178);
            var zoom=(Slider)((StackPanel)scale).Children[0];
            AutomationProperties.SetName(zoom,"头像缩放");
            Add(tools,SettingRow("缩放",scale,null,38));
            Add(tools,Pad(T("拖动头像调整位置，滚动鼠标滚轮缩放。",12,Muted),0,3,0,13));
            Add(tools,Line());
            var localIds=LocalAvatars.All().ToList();int localCount=localIds.Count;
            var info=T("已自动保存",12,Muted);
            portraitChanged=delegate{
                labelMode.Text=ShuffleEnabled?"固定头像":"当前头像";
                info.Text=!ShuffleEnabled?"已自动保存":p.RandomAvatarSource==1&&localCount==0?"请先导入本地头像":"当前显示 · "+ShownAvatarName;
                info.ToolTip=ShuffleEnabled?"大图用于选择和调整固定头像。关闭两个随机开关后，会恢复这张头像。":null;
            };
            var lower=GridOf("* a");lower.Height=36;Add(lower,info);Add(lower,remove,1);Add(tools,lower);
            Add(left,PanelOf(tools,false,14));
            var upload=ActionBtn("\uE898","导入本地头像",BrowseFaces,true);
            AutomationProperties.SetName(upload,"导入本地头像");
            upload.Height=40;Add(left,Pad(upload,0,12));
            var note=T("支持拖入 JPG、PNG、BMP 或 WebP，最大 32 MiB。",12,Muted);
            note.ToolTip="副本仅保存在本机，不上传图片或文件名。";
            note.TextTrimming=TextTrimming.CharacterEllipsis;note.Height=18;Add(left,Pad(note,3,8,3));
            Add(grid,left);

            var right=GridOf("*","a a * a");right.Height=552;
            var tabs=GridOf("a *");tabs.Height=39;
            var official=Btn("官方干员",delegate{},Ink,White,33,12);
            var local=Btn("本地头像",delegate{},White,Ink,33,12);
            AutomationProperties.SetName(official,"官方干员");AutomationProperties.SetName(local,"本地头像");
            Add(tabs,Row(official,Pad(local,2)));
            var query=new TextBox{Margin=new Thickness(30,0,25,0),Height=32,VerticalContentAlignment=V.Center,
                Background=Ghost,BorderThickness=new Thickness(0),FontFamily=Ya,FontSize=13,Foreground=Ink};
            AutomationProperties.SetName(query,"搜索头像");
            var watermark=Pad(T("搜索名字或代号",12,Muted),31,0,24);watermark.IsHitTestVisible=false;
            var search=GridOf("*");search.Height=33;search.Background=White;search.Width=220;search.HorizontalAlignment=H.Right;
            var magnifier=I("\uE721",13,Muted);magnifier.HorizontalAlignment=H.Left;
            var clear=Btn(I("\uE711",11,Muted),()=>query.Clear(),Ghost,Ink,27,7);clear.HorizontalAlignment=H.Right;
            AutomationProperties.SetName(clear,"清除头像搜索");
            Add(search,Pad(magnifier,10));Add(search,watermark);Add(search,query);Add(search,clear);
            Add(tabs,Pad(search,12),1);Add(right,tabs);
            Add(right,Pad(Line(),0,9,0,7),0,1);
            var tiles=new WrapPanel{Orientation=Orientation.Horizontal};
            var empty=T("",14,Muted);empty.HorizontalAlignment=H.Center;empty.VerticalAlignment=V.Center;
            var pane=GridOf("*");
            var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=tiles};
            Add(pane,scroll);Add(pane,empty);Add(right,pane,0,2);
            var bottom=GridOf("* a");bottom.Height=38;
            var last=T("",12,Muted);last.TextTrimming=TextTrimming.CharacterEllipsis;Add(bottom,last);
            var site=Btn("官网干员情报  ↗",()=>OpenLink("https://endfield.hypergryph.com/operator"),Ghost,Ink,30,4,12);
            Add(bottom,site,1);Add(right,Pad(bottom,0,6),0,3);
            Add(grid,PanelOf(right,false,14),2);

            var tileButtons=new Dictionary<string,Button>();
            var tileRings=new Dictionary<string,Border>();
            var labels=new Dictionary<string,TextBlock>();
            var photos=new Dictionary<string,BitmapSource>();
            var names=localIds.ToDictionary(id=>id,id=>LocalAvatars.Name(id)??"本地头像");
            int localLimit=32;
            if(avatarLocal)localLimit=Math.Max(localLimit,localIds.IndexOf(avatarKey)+1);
            Action active=delegate{
                name.Text=avatarName;name.ToolTip=avatarName;en.Text=avatarEnglish;
                type.Text=LocalKey(avatarKey)?"LOCAL":"OPERATOR";
                remove.Visibility=LocalKey(avatarKey)?Visibility.Visible:Visibility.Collapsed;
                setting=true;zoom.Value=avatarCrop==null?100:avatarCrop.Zoom;setting=false;
                foreach(var kv in tileButtons){
                    bool current=kv.Key==avatarKey;
                    kv.Value.Background=current?Ink:Ghost;
                    tileRings[kv.Key].BorderBrush=current?Yellow:B("#30404548");
                    labels[kv.Key].Foreground=current?White:Ink;
                }
            };
            Action resetFrame=delegate{
                avatarCrop=new AvatarCrop();FrameAvatar();active();
            };
            reset.Click+=delegate{resetFrame();};
            Point point=new Point();Rect start=Rect.Empty;
            edit.MouseLeftButtonDown+=(s,e)=>{
                if(avatarCrop==null)return;e.Handled=true;
                if(e.ClickCount>1){resetFrame();return;}
                point=e.GetPosition(edit);start=avatarInk.Viewbox;edit.CaptureMouse();
            };
            edit.MouseMove+=(s,e)=>{
                if(!edit.IsMouseCaptured||start.IsEmpty)return;
                if(e.LeftButton!=MouseButtonState.Pressed){edit.ReleaseMouseCapture();return;}
                var delta=e.GetPosition(edit)-point;
                avatarCrop.X=start.X+start.Width*(.5-delta.X/148);
                avatarCrop.Y=start.Y+start.Height*(.5-delta.Y/148);
                FrameAvatar();
            };
            edit.MouseLeftButtonUp+=(s,e)=>{edit.ReleaseMouseCapture();e.Handled=true;};
            edit.PreviewMouseWheel+=(s,e)=>{zoom.Value=Math.Max(100,Math.Min(400,zoom.Value+Math.Sign(e.Delta)*10));e.Handled=true;};

            Func<string,string,bool> matches=(cn,code)=>{
                string text=query.Text.Trim();
                return text.Length==0||cn.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0||code.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;
            };
            Action<string,string,string,Func<BitmapSource>> tile=(id,cn,code,load)=>{
                BitmapSource picture;
                if(!photos.TryGetValue(id,out picture))photos[id]=picture=load();
                if(picture==null)return;
                var thumb=FaceTile(new ImageBrush(picture){Stretch=Stretch.UniformToFill},58);
                var rim=new Border{Child=thumb,Height=64,Width=64,CornerRadius=new CornerRadius(33),
                    BorderThickness=new Thickness(2),HorizontalAlignment=H.Center,Background=B("#E4E6E4")};
                var caption=T(cn,12,Ink,true);caption.TextAlignment=TextAlignment.Center;caption.Width=80;caption.TextTrimming=TextTrimming.CharacterEllipsis;
                var box=Stack();Add(box,rim);Add(box,Pad(caption,0,4));
                var b=Btn(box,()=>{PickPortrait(id);active();},Ghost,Ink,85,0);
                b.Width=87;b.ToolTip=code==""?cn:cn+"   /   "+code;
                AutomationProperties.SetName(b,"选择头像 "+cn);
                tileButtons[id]=b;tileRings[id]=rim;labels[id]=caption;
                Add(tiles,Pad(b,2,2,2,2));
            };
            Action populate=delegate{
                tiles.Children.Clear();tileButtons.Clear();labels.Clear();tileRings.Clear();
                bool blank=string.IsNullOrEmpty(query.Text);watermark.Visibility=blank?Visibility.Visible:Visibility.Collapsed;
                clear.Visibility=blank?Visibility.Collapsed:Visibility.Visible;
                official.Content="官方干员  "+Roster.Count;local.Content="本地头像  "+localIds.Count;
                official.Background=avatarLocal?White:Ink;official.Foreground=avatarLocal?Ink:White;
                local.Background=avatarLocal?Ink:White;local.Foreground=avatarLocal?White:Ink;
                if(!avatarLocal){
                    foreach(var op in Roster){
                        var item=op;var cn=DisplayName(item);
                        if(matches(cn,item.Codename??""))tile(item.Key,cn,item.Codename??"",()=>FaceImage(item));
                    }
                }else{
                    int n=0;
                    foreach(var id in localIds){
                        string label=names[id];if(!matches(label,""))continue;
                        if(++n>localLimit){Add(tiles,Pad(Btn("加载更多",()=>{localLimit+=32;redrawFaces();},White),4,25));break;}
                        var item=id;
                        tile(id,label,"",()=>LocalAvatars.Thumbnail(item));
                    }
                }
                empty.Text=avatarLocal&&localIds.Count==0?"将本地图片拖到这里，或点击「导入本地头像」":"没有匹配的头像";
                empty.Visibility=tiles.Children.Count==0?Visibility.Visible:Visibility.Collapsed;
                active();
            };
            redrawFaces=delegate{photos.Clear();populate();};
            official.Click+=delegate{avatarLocal=false;query.Clear();scroll.ScrollToHome();populate();};
            local.Click+=delegate{avatarLocal=true;query.Clear();scroll.ScrollToHome();populate();};
            query.TextChanged+=delegate{scroll.ScrollToHome();populate();};
            Watch(delegate{
                last.Text=AvatarStatus();last.Foreground=avatarProblem==null?Muted:AlarmRed;
                sync.IsEnabled=avatarRequest==null;upload.IsEnabled=!importingFaces;
            });
            wrap.AllowDrop=true;
            wrap.DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            wrap.Drop+=(s,e)=>{var paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null)ImportFaces(paths);e.Handled=true;};
            populate();
            scroll.Loaded+=delegate{
                Button selected;
                if(avatarKey!=null&&tileButtons.TryGetValue(avatarKey,out selected))selected.BringIntoView();
            };
            ConfigureIsland();portraitChanged();return wrap;
        }
    }
}
