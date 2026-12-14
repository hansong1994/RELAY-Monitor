using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        Artwork editingArt;
        string editMessage;
        PictureFrame[] draft;
        bool loadingEditor;

        async void EditPicture(Artwork item,string message=""){
            if(loadingEditor||importing||closing)return;
            if(item.Id==artwork.Id)item=artwork;
            if(item.Image==null){
                loadingEditor=true;
                galleryMessage="正在读取图片…";RefreshUI();
                try{
                    await pictureReader.WaitAsync();
                    try{item=await System.Threading.Tasks.Task.Run(()=>item.Open());}
                    finally{pictureReader.Release();}
                }catch(Exception){
                    galleryMessage="这张图片暂时无法读取，请重新导入";RefreshUI();return;
                }finally{loadingEditor=false;}
                if(page!=6||closing||!galleryLocal)return;
            }
            galleryMessage="";editMessage=message;
            editingArt=item;
            draft=new[]{item.ReadFrame(p,false),item.ReadFrame(p,true)};
            Navigate(7);
        }

        void CommitPicture(){
            var item=editingArt;
            if(item==null)return;
            for(int i=0;i<2;i++){
                string key=item.FrameKey(i==1);
                if(draft[i]==null)p.Frames.Remove(key);else p.Frames[key]=draft[i].Copy();
            }
            bool follow=FollowingArtwork&&item.Id==latestArtwork.Id;
            p.PinnedArtwork=follow?"":item.Id;
            ApplyArtwork(item);
            galleryLocal=item.IsLocal;
            galleryMessage="已保存构图"+(follow?"，继续跟随最新插画":"，已固定为背景");
            Save();Navigate(6);
        }

        FrameworkElement FrameEditor(){
            var wrap=Stack();
            var title=T(editingArt.Title,14,Ink,true);title.MaxWidth=286;title.ToolTip=editingArt.Title;
            var save=ActionBtn("\uE73E","保存并使用",CommitPicture,true);
            AutomationProperties.SetName(save,"保存并使用");
            var cancel=Btn("取消",()=>Navigate(6));cancel.ToolTip="取消调整并返回图库    Esc";
            AutomationProperties.SetName(cancel,"取消调整");
            var tools=Row(Pad(title,0,0,20),cancel,Pad(save,8));
            Add(wrap,Pad(PageHeading("调整构图","FRAMING",tools),24,0,24));
            var tips=GridOf("a * a");tips.Height=42;tips.Background=Ribbon;
            Add(tips,Pad(I("\uE7C9",16,Yellow),16,0,10));
            Add(tips,T("拖动图片调整位置，滚轮缩放。双击预览可还原这一处的构图。",13,White),1);
            Add(tips,Pad(T("100%   —   400%",12,Yellow,true,Mono),12,0,16),2);
            Add(wrap,Pad(tips,24,0,24,4));
            if(editMessage!="")Add(wrap,Pad(T(editMessage,13,Ink),24,9,24,0));
            AddFramePanel(wrap,false);
            AddFramePanel(wrap,true);
            Add(wrap,Pad(T("总览和 MINI 可分别调整。100% 时图片刚好铺满画面，放大后可以向更多方向移动。",13,Muted),24,16,24,18));
            return wrap;
        }

        void AddFramePanel(Panel wrap,bool compact){
            int index=compact?1:0;
            string place=compact?"MINI":"总览";
            var subject=editingArt;
            var brush=new ImageBrush(subject.Image){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.Fill};
            var preview=GridOf("*");preview.Background=Ghost;preview.ClipToBounds=true;
            preview.Cursor=Cursors.SizeAll;
            if(compact){
                var scaled=new Viewbox{Child=Mini.Preview(brush,p.WidgetPin,logoInk),Stretch=Stretch.Uniform,IsHitTestVisible=false};
                Add(preview,scaled);
                preview.MaxWidth=540;preview.HorizontalAlignment=H.Center;preview.VerticalAlignment=V.Center;
            }else{
                var hero=Hero(brush);hero.IsHitTestVisible=false;Add(preview,hero);
            }
            AutomationProperties.SetName(preview,place+"图片预览");
            var controls=compact?GridOf("*","46 46 46"):GridOf("* 28 * 28 *");
            var sliders=new Slider[3];
            var labels=new TextBlock[3];
            string[] names={"缩放","水平位置","垂直位置"};
            for(int i=0;i<3;i++){
                var row=GridOf("a * 55");
                var slider=sliders[i]=new Slider{Minimum=i==0?100:0,Maximum=i==0?400:100,
                    TickFrequency=1,SmallChange=1,LargeChange=i==0?10:5,IsMoveToPointEnabled=true,
                    IsSnapToTickEnabled=true,VerticalAlignment=V.Center};
                AutomationProperties.SetName(slider,place+names[i]);
                var label=labels[i]=T("",14,Ink,true,Mono);label.TextAlignment=TextAlignment.Right;
                var caption=T(names[i],14,Ink,true);if(compact)caption.Width=70;
                Add(row,caption);Add(row,Pad(slider,12),1);Add(row,label,2);
                Add(controls,row,compact?0:i*2,compact?i:0);
            }
            bool updating=false;
            double ratio=1;
            PictureFrame view=null;
            Action update=delegate{
                if(preview.ActualWidth<=0||preview.ActualHeight<=0||editingArt!=subject)return;
                ratio=compact?subject.FrameRatio(Mini.ArtWidth,Mini.ArtHeight):subject.FrameRatio(preview.ActualWidth,preview.ActualHeight);
                view=draft[index]??subject.DefaultFrame(ratio,compact);
                var area=view.Window(ratio);
                brush.Viewbox=area;
                updating=true;
                var numbers=new[]{view.Zoom,view.X,view.Y};
                for(int i=0;i<3;i++){
                    sliders[i].IsEnabled=i==0||(i==1?area.Width:area.Height)<1-1e-8;
                    sliders[i].Value=Math.Round(numbers[i]*100);
                    labels[i].Text=sliders[i].Value+"%";
                    labels[i].Foreground=sliders[i].IsEnabled?Ink:Muted;
                }
                updating=false;
            };
            Action reset=delegate{draft[index]=null;update();};
            preview.SizeChanged+=delegate{update();};
            preview.Loaded+=delegate{update();};
            for(int i=0;i<3;i++){
                int which=i;
                sliders[i].ValueChanged+=(s,e)=>{
                    if(updating||view==null)return;
                    if(which==0)view.Scale(ratio,e.NewValue/100,.5,.5);
                    else if(which==1)view.X=e.NewValue/100;
                    else view.Y=e.NewValue/100;
                    draft[index]=view;update();
                };
            }
            Point origin=new Point();
            Rect start=Rect.Empty;
            preview.MouseLeftButtonDown+=(s,e)=>{
                e.Handled=true;
                if(e.ClickCount>1){reset();return;}
                origin=e.GetPosition(preview);start=brush.Viewbox;
                preview.CaptureMouse();
            };
            preview.MouseMove+=(s,e)=>{
                if(!preview.IsMouseCaptured||view==null)return;
                if(e.LeftButton!=MouseButtonState.Pressed){preview.ReleaseMouseCapture();return;}
                var delta=e.GetPosition(preview)-origin;
                view.Pan(start,delta.X/preview.ActualWidth,delta.Y/preview.ActualHeight);
                draft[index]=view;update();e.Handled=true;
            };
            preview.MouseLeftButtonUp+=(s,e)=>{preview.ReleaseMouseCapture();e.Handled=true;};
            preview.PreviewMouseWheel+=(s,e)=>{
                if(view==null)return;
                var pointer=e.GetPosition(preview);
                view.Scale(ratio,view.Zoom+e.Delta/1200d,pointer.X/preview.ActualWidth,pointer.Y/preview.ActualHeight);
                draft[index]=view;update();e.Handled=true;
                if(preview.IsMouseCaptured){origin=pointer;start=brush.Viewbox;}
            };
            var restore=ActionBtn("\uE777","还原默认",reset);
            AutomationProperties.SetName(restore,"还原"+place+"构图");
            bool enabled=compact?p.WidgetArt:p.ShowBanner;
            var buttonRow=Row();
            if(!enabled)Add(buttonRow,Pad(T("插画已隐藏，可在设置中开启",12,Muted),0,0,14));
            Add(buttonRow,restore);
            var head=Topline(compact?"桌面工具":"总览横幅",compact?"02   /   MINI":"01   /   OVERVIEW",buttonRow);
            head.Height=56;Add(wrap,Pad(head,24,0,24));
            if(compact){
                var both=GridOf("* 28 *");
                Add(both,preview);Add(both,controls,2);
                Add(wrap,Pad(PanelOf(both,false,18),24,0,24));
            }else{
                Add(wrap,preview);
                controls.Height=30;
                Add(wrap,Pad(PanelOf(controls,false,14),24,10,24));
            }
        }
    }
}
