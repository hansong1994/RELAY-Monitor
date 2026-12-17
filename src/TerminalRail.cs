using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        internal sealed partial class Terminal
        {
            // Keep this layer alive when the application catalogue finishes loading.
            // The camera owns its transform; scrolling only moves the rows inside it.
            readonly Grid RailLayer=new Grid();
            const int VisibleRows=5, RowPitch=79, TileW=90, TileH=67;
            readonly List<Grid> railRows=new List<Grid>();
            readonly DispatcherTimer railTimer=new DispatcherTimer(DispatcherPriority.Input)
                {Interval=TimeSpan.FromMilliseconds(16)};
            Grid railClip, coverStrip, coverGroup;
            Button upperKey, lowerKey;
            readonly Border[] coverMarks=new Border[3];
            int coverIndex, coverAge;
            double railPosition, railGoal, dragStart, dragOrigin, lastY, velocity;
            int lastTime, wheelStamp, wheelDelta;
            bool tracking, dragging;
            int LastRow { get { return Math.Max(0,railRows.Count-VisibleRows); } }

            void BuildRail()
            {
                ReleaseRail();
                pins.Children.Clear();
                RailLayer.Children.Clear();
                Add(pins,RailLayer);

                bool picking=assign!=null, managing=picking||editing;
                BuildCovers();
                var pencil=Keycap(managing?"结束编辑":"编辑快捷访问",
                    Row(I(managing?"\uE73E":"\uE70F",13,managing?Ink:Yellow),
                        Pad(T(managing?"完成":"编辑入口",12,managing?Ink:White,true),6)),
                    delegate{if(managing)Back();else EditPins();},92,23,managing?Yellow:Shade);
                pencil.ToolTip=picking?"取消替换":editing?"完成编辑":"编辑右侧的十个快捷入口";
                At(RailLayer,pencil,748,99,92,23);

                upperKey=RailArrow(true);lowerKey=RailArrow(false);
                railClip=At(RailLayer,new Grid{ClipToBounds=true,Background=Ghost},738,124,287,400);
                railClip.PreviewMouseWheel+=(s,e)=>{
                    // Accumulate partial wheel ticks from high-resolution touchpads.
                    if(e.Timestamp-wheelStamp>250||Math.Sign(wheelDelta)!=Math.Sign(e.Delta))wheelDelta=0;
                    wheelStamp=e.Timestamp;
                    wheelDelta+=e.Delta;
                    if(Math.Abs(wheelDelta)>=120){ScrollRail(railGoal-wheelDelta/120);wheelDelta%=120;}
                    e.Handled=true;
                };
                railClip.PreviewMouseLeftButtonDown+=(s,e)=>{
                    railTimer.Stop();
                    dragStart=lastY=e.GetPosition(railClip).Y;
                    lastTime=e.Timestamp;dragOrigin=railPosition;
                    velocity=0;tracking=true;
                };
                railClip.PreviewMouseMove+=DragRail;
                railClip.PreviewMouseLeftButtonUp+=(s,e)=>{
                    if(dragging)e.Handled=true;
                    EndRailDrag(e.Timestamp);
                };
                railClip.LostMouseCapture+=(s,e)=>{
                    if(dragging&&e.OriginalSource==railClip)EndRailDrag(e.Timestamp);
                };

                // Only the first ten positions belong to MenuPins. The following
                // pairs are RELAY settings and never take over an editable slot.
                for(int i=0;i<5;i++) RailRow(RailPin(2*i),RailPin(2*i+1));
                if(!managing)
                {
                    RailRow(RailLink("桌面工具","\uE770",()=>PanelPage(12)),RailLink("任务栏","\uECAA",()=>PanelPage(4)));
                    RailRow(RailLink("灵动岛","\uE7F4",()=>PanelPage(10)),RailLink("歌词设置","\uE8D6",()=>PanelPage(18)));
                    RailRow(RailLink("测温与显卡","\uE9CA",()=>PanelPage(8)),RailLink("外设电量","\uE83F",()=>Go(delegate{host.Reveal();host.OpenPeripherals(5);})));
                    RailRow(RailLink("窗口外观","\uE771",()=>PanelPage(13)),RailLink("设置中心","\uE713",()=>PanelPage(5)));
                }
                else
                {
                    var callout=picking?"将「"+assign.Name+"」固定到右侧所选位置":"点击右侧入口更换，点击 × 移除";
                    var panel=Box(B("#F012171B"),Pad(Center(T(callout,15,White,true)),12,0,12));
                    panel.BorderBrush=Yellow;panel.BorderThickness=new Thickness(4,0,0,0);
                    At(pins,panel,338,257,388,44);
                    if(editing)At(pins,Keycap("恢复默认入口",T("恢复默认入口",13,Ink,true),ResetPins,122,34,Yellow),471,313,122,34);
                }
                SetRail(railGoal=Math.Min(LastRow,Math.Round(railPosition)));
                railTimer.Tick+=EaseRail;
            }

            Grid RailPin(int index)
            {
                string id=host.p.MenuPins[index];
                Entry entry;byId.TryGetValue(id,out entry);
                string label=entry!=null?entry.Name:id==""?"添加":host.scanning?"读取中":"重新选择";
                var icon=entry==null?Center(I(id==""?"\uE710":"\uE8B7",25,Ink)):EntryIcon(entry,26,Ink);
                var key=RailCell(label,icon,()=>Tile(index,entry),entry==null,true);
                key.ToolTip=label+(assign!=null?"  ·  替换为 "+assign.Name:editing?"  ·  点击更换":"  ·  右键更换");
                key.MouseRightButtonUp+=(s,e)=>{e.Handled=true;if(assign==null)Browse(index);};
                var holder=new Grid();
                Add(holder,key);
                if(editing&&id!="")
                {
                    var remove=Keycap("移除"+label,Center(I("\uE711",11,White)),delegate{Pin(index,"");Display();},21,21,Dark);
                    At(holder,remove,TileW-20,0,21,21);
                    remove.ToolTip="从快捷访问移除";
                }
                return holder;
            }

            Button RailLink(string name,string glyph,Action action)
            {
                return RailCell(name,Center(I(glyph,25,Ink)),action,false,false);
            }

            Button RailCell(string label,FrameworkElement icon,Action action,bool empty,bool editable)
            {
                var faceGrid=GridOf("*","36 21");
                faceGrid.Width=80;faceGrid.Height=57;
                icon.HorizontalAlignment=H.Center;icon.VerticalAlignment=V.Center;
                if(icon is TextBlock)((TextBlock)icon).FontWeight=FontWeights.Bold;
                Add(faceGrid,icon);
                Add(faceGrid,Center(T(label,label.Length>5?12:13.5,Ink,true)),0,1);
                var baseColor=empty?B("#B3DFE1E1"):Ramp("#F9FBFCFB","#E5CECFCD",87);
                var layer=new Grid{Width=TileW,Height=TileH,Background=Ghost};
                var plate=new Border{CornerRadius=new CornerRadius(7),BorderBrush=B("#81F0F2EF"),
                    BorderThickness=new Thickness(1),Background=B("#9B171A1D"),RenderTransform=new TranslateTransform(-4,4)};
                Add(layer,plate);
                var surface=Add(layer,new Grid());
                var edge=editing||assign!=null?Yellow:B("#D3FAFBF8");
                var frame=Add(surface,new Border{CornerRadius=new CornerRadius(7),Padding=new Thickness(2),
                    BorderBrush=edge,BorderThickness=new Thickness(1),Background=B("#88393A38")});
                var face=new Border{CornerRadius=new CornerRadius(5),Background=baseColor,Child=faceGrid};
                frame.Child=face;
                if(!editable)At(surface,Stripes(14,4,B("#A0343739")),7,6,14,4);
                return PortAction((editing?"更换":assign!=null?"替换":"")+label,action,layer,surface,hot=>{
                    frame.BorderBrush=hot?Yellow:edge;
                    face.Background=hot?Yellow:baseColor;
                });
            }

            Button RailArrow(bool up)
            {
                var panel=new Grid{Width=110,Height=22};
                Add(panel,Box(B("#5AFFFFFF"),null,1,110));
                var icon=Symbol(up?"M0,7 L9,0 18,7 15,9 9,5 3,9 Z":"M0,2 L3,0 9,4 15,0 18,2 9,9 Z",16,White);
                Add(panel,Box(Dark,icon,17,29));
                var key=Keycap(up?"向上滚动快捷入口":"向下滚动快捷入口",panel,
                    ()=>ScrollRail(railGoal+(up?-1:1)),110,22);
                key.ToolTip=up?"上一行":"下一行";
                return At(RailLayer,key,up?853:795,up?101:527,110,22);
            }

            void RailRow(FrameworkElement first,FrameworkElement second)
            {
                var row=GridOf("90 9 90");
                Add(row,first);Add(row,second,2);
                At(railClip,row,0,0,189,TileH);
                int index=railRows.Count;
                row.GotKeyboardFocus+=delegate{
                    if(index<railPosition)ScrollRail(index);
                    else if(index>railPosition+VisibleRows-1)ScrollRail(index-VisibleRows+1);
                };
                var transform=new TransformGroup();
                transform.Children.Add(new SkewTransform());
                transform.Children.Add(new RotateTransform(-1.65));
                transform.Children.Add(new TranslateTransform());
                railRows.Add(row);
                row.RenderTransformOrigin=new Point(.5,.5);row.RenderTransform=transform;
            }

            void SetRail(double offset)
            {
                railPosition=offset;
                upperKey.IsEnabled=offset>.001;
                lowerKey.IsEnabled=offset<LastRow-.001;
                for(int i=0;i<railRows.Count;i++)
                {
                    double top=8+(i-offset)*RowPitch;
                    // Follow a shallow arc, with the outer edge leaning towards
                    // the tangent. Keep the labels readable at either extreme.
                    double dy=top+124+TileH*.5-293;
                    var row=railRows[i];
                    // Fade off the last few pixels (especially the projecting
                    // back plates). Keep clipped buttons in the tab sequence.
                    row.Opacity=Math.Min(1,Math.Max(0,Math.Min(top+TileH,400-top)/20));
                    row.IsHitTestVisible=row.Opacity>.35;
                    var transforms=((TransformGroup)row.RenderTransform).Children;
                    ((SkewTransform)transforms[0]).AngleX=Math.Max(-15,Math.Min(15,-dy*.084));
                    var move=(TranslateTransform)transforms[2];
                    move.X=81-.00148*dy*dy;
                    move.Y=top;
                }
            }

            void ScrollRail(double target)
            {
                railGoal=Math.Max(0,Math.Min(LastRow,Math.Round(target)));
                if(Motion&&Math.Abs(railGoal-railPosition)>.002)railTimer.Start();
                else {railTimer.Stop();SetRail(railGoal);}
            }

            void EaseRail(object sender,EventArgs e)
            {
                if(!railClip.IsVisible||!Motion||Math.Abs(railGoal-railPosition)<.006)
                {
                    railTimer.Stop();SetRail(railGoal);
                }
                else SetRail(railPosition+(railGoal-railPosition)*.31);
            }

            void DragRail(object sender,MouseEventArgs e)
            {
                if(!tracking||LastRow==0)return;
                if(e.LeftButton!=MouseButtonState.Pressed){EndRailDrag(e.Timestamp);return;}
                double y=e.GetPosition(railClip).Y;
                if(!dragging)
                {
                    if(Math.Abs(y-dragStart)<5)return;
                    // Taking capture from ButtonBase cancels the pending click.
                    if(!railClip.CaptureMouse()){tracking=false;return;}
                    dragging=true;
                }
                int dt=e.Timestamp-lastTime;
                if(dt>0)velocity=.5*velocity+.5*(lastY-y)/dt;
                lastY=y;lastTime=e.Timestamp;
                double offset=dragOrigin+(dragStart-y)/RowPitch;
                if(offset<0)offset=Math.Max(-.24,offset*.22);
                if(offset>LastRow)offset=LastRow+Math.Min(.24,(offset-LastRow)*.22);
                SetRail(offset);e.Handled=true;
            }

            void EndRailDrag(int stamp)
            {
                tracking=false;
                if(!dragging){ScrollRail(railPosition);return;}
                dragging=false;
                if(railClip.IsMouseCaptured)railClip.ReleaseMouseCapture();
                var inertia=Motion&&stamp-lastTime<90?Math.Max(-2,Math.Min(2,velocity*125/RowPitch)):0;
                ScrollRail(railPosition+inertia);
            }

            void ReleaseRail()
            {
                tracking=dragging=false;
                wheelDelta=0;
                if(railClip!=null&&railClip.IsMouseCaptured)railClip.ReleaseMouseCapture();
                railTimer.Stop();railTimer.Tick-=EaseRail;
                railRows.Clear();
            }

            void StopRail()
            {
                ReleaseRail();
                railPosition=railGoal=coverIndex=coverAge=0;
            }

            static readonly string[] CoverTitles={"插画图库","灵动岛头像","液态玻璃"};
            Button coverButton;
            void BuildCovers()
            {
                coverGroup=At(RailLayer,new Grid(),736,15,226,83);
                coverGroup.RenderTransformOrigin=new Point(.5,.5);
                var lean=new TransformGroup();
                lean.Children.Add(new SkewTransform(10,0));lean.Children.Add(new RotateTransform(-2.2));
                coverGroup.RenderTransform=lean;
                At(coverGroup,new Border{Background=B("#AC0C1014"),CornerRadius=new CornerRadius(5)},5,5,224,69);
                var viewport=new Canvas{Width=216,Height=64,ClipToBounds=true,Background=Dark};
                coverStrip=Add(viewport,new Grid{Width=648,Height=64,RenderTransform=new TranslateTransform()});
                for(int i=0;i<3;i++)
                {
                    var card=At(coverStrip,new Grid{ClipToBounds=true},i*216,0,216,64);
                    var picture=host.artwork.Cover();
                    if(i==0)Add(card,Box(picture));
                    if(i==1)
                    {
                        Add(card,Box(Ramp("#1D2B32","#848273",22)));
                        Add(card,Box(Contours.TaskbarTexture)).Opacity=.48;
                        var portrait=host.ShownAvatarInk;
                        if(portrait.ImageSource!=null)At(card,FaceTile(portrait,84),119,-6,84,84);
                        else At(card,EndfieldLogo(49,Yellow),134,7,48,49);
                    }
                    if(i==2)
                    {
                        Add(card,Box(picture)).Opacity=.52;
                        Add(card,Box(Ramp("#85355665","#3ADDFFFA",10)));
                        Add(card,Box(Contours.TaskbarTexture)).Opacity=.6;
                        At(card,new Border{CornerRadius=new CornerRadius(14),BorderBrush=White,
                            BorderThickness=new Thickness(1),Background=Ramp("#8AFFFFFF","#08FFFFFF",70)},130,11,68,42);
                    }
                    Add(card,Box(Ramp("#D9101416","#00121619",5)));
                    At(card,Stripes(216,64,B("#16FFFFFF")),0,0,216,64);
                    At(card,T(CoverTitles[i],16,White,true),11,29,128,28);
                    At(card,Box(Yellow),12,23,21,2);
                    At(card,Center(I("\uE76C",13,White)),191,31,18,24);
                }
                var rim=new Border{Child=viewport,BorderBrush=Ramp("#FFF02B","#63675F",7),
                    BorderThickness=new Thickness(2),Background=Dark,CornerRadius=new CornerRadius(5),Padding=new Thickness(2)};
                coverButton=At(coverGroup,Keycap("",rim,delegate{
                    if(coverIndex==0)Go(delegate{host.Reveal();host.OpenGallery();});
                    else if(coverIndex==1)Go(delegate{host.Reveal();host.OpenAvatars();});
                    else Go(delegate{host.Reveal();host.OpenOptics(5);});
                },224,72),0,0,224,72);
                coverButton.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Left||e.Key==Key.Right){SelectCover((coverIndex+(e.Key==Key.Left?2:1))%3,true);e.Handled=true;}
                };
                var tag=Box(B("#C2352D"),Center(T("QUICK  LINK",9,White,true,Din)));
                At(coverGroup,tag,4,-8,69,13).IsHitTestVisible=false;
                for(int i=0;i<3;i++)
                {
                    int number=i;
                    coverMarks[i]=Box(Mist,null,2.5,65);
                    string hint="切换至"+CoverTitles[i];
                    var tab=Keycap(hint,coverMarks[i],()=>SelectCover(number,true),71,14);
                    tab.ToolTip=hint;
                    At(coverGroup,tab,6+i*71,70,71,14);
                }
                SelectCover(coverIndex,false);
            }

            void SelectCover(int number,bool animate)
            {
                coverIndex=number;coverAge=0;
                coverButton.ToolTip=CoverTitles[number];
                AutomationProperties.SetName(coverButton,CoverTitles[number]);
                for(int i=0;i<3;i++)coverMarks[i].Background=i==number?Yellow:Mist;
                var slide=(TranslateTransform)coverStrip.RenderTransform;
                double before=slide.X;
                slide.BeginAnimation(TranslateTransform.XProperty,null);
                slide.X=-216*number;
                if(animate&&Motion)slide.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(before,slide.X,TimeSpan.FromMilliseconds(255)){
                        EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
            }

            void TickRail()
            {
                if(!Motion||coverGroup==null||!coverGroup.IsVisible||editing||assign!=null||
                    coverGroup.IsMouseOver||coverGroup.IsKeyboardFocusWithin||flyout!=null)return;
                if(++coverAge>=6)SelectCover((coverIndex+1)%3,true);
            }
        }
    }
}
