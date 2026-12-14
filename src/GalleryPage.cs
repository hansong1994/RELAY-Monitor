using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        // The reference used for version checks is independent of the displayed
        // image. A check may finish while the user is choosing a background.
        Artwork latestArtwork;
        bool FollowingArtwork { get {return string.IsNullOrEmpty(p.PinnedArtwork);} }
        string galleryMessage="";
        int galleryPage;
        const int PerPage=8;
        readonly Dictionary<string,Artwork> thumbnails=new Dictionary<string,Artwork>();

        void ApplyArtwork(Artwork item){
            artwork=item;
            if(mini!=null)mini.ChangeArtwork(item);
        }
        void PrepareGallery(){
            galleryPage=0;galleryLocal=artwork.IsLocal;
            var index=(galleryLocal?Artwork.LocalEntries():Artwork.Catalog(latestArtwork)).FindIndex(item=>item.Id==artwork.Id);
            if(index>0)galleryPage=index/PerPage;
            Navigate(6);
        }
        void ChooseBackground(Artwork item,bool follow){
            try{
                var selected=follow?latestArtwork:item.Id==artwork.Id?artwork:item.Open();
                p.PinnedArtwork=follow?"":selected.Id;
                ApplyArtwork(selected);
                galleryMessage=follow?"已恢复跟随最新插画":"已固定「"+selected.Title+"」";
                if(follow){galleryPage=0;galleryLocal=false;}
                if(!test)Save();
            }catch(Exception){
                galleryMessage="无法读取这张插画，已保留原背景";
            }
            Navigate(6,true);
        }
        FrameworkElement GalleryPage(){
            var wrap=Pad(Stack(),24,0,24,14);
            wrap.Background=Ghost;EnablePictureDrop(wrap);
            var official=Artwork.Catalog(latestArtwork);
            var personal=Artwork.LocalEntries();
            var entries=galleryLocal?personal:official;
            int pages=Math.Max(1,(entries.Count+PerPage-1)/PerPage);
            galleryPage=Math.Min(galleryPage,pages-1);
            var follow=Switch("跟随最新插画",FollowingArtwork,on=>ChooseBackground(artwork,on));
            var run=ActionBtn("\uE72C","立即更新插画",()=>CheckArtwork(true));
            AutomationProperties.SetName(run,"立即更新插画");
            var back=BackButton(galleryReturn);
            var load=ActionBtn("\uE8E5","导入本地图片",PickLocalPictures,true);
            AutomationProperties.SetName(load,"导入本地图片");
            load.ToolTip="支持多选，也可直接拖入图片";
            var actions=Row(T("跟随最新",14,Ink,true),Pad(follow,10,0,19),back,Pad(run,8),Pad(load,8));
            Add(wrap,PageHeading("插画图库","GALLERY",actions));
            var cover=GridOf("*");cover.Height=144;cover.ClipToBounds=true;
            cover.Background=artwork.Banner(p,cover);
            RenderOptions.SetBitmapScalingMode(cover,BitmapScalingMode.HighQuality);
            var shade=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(225,14,19,24),0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(161,14,19,24),.24));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0,14,19,24),.53));
            Add(cover,Box(shade));
            var name=Stack();name.VerticalAlignment=V.Center;
            Add(name,Row(Box(Yellow,Pad(T(artwork.Tag,13,Ink,true,Mono),9,0,9),22),
                Pad(T(FollowingArtwork?"当前背景   /   跟随最新":"当前背景   /   已固定",13,White,true),10)));
            var title=T(artwork.Title,26,White,true);title.MaxWidth=365;title.HorizontalAlignment=H.Left;title.ToolTip=artwork.Title;
            Add(name,Pad(title,0,7,0,7));
            Add(name,T(FollowingArtwork?"选择下方插画即可固定背景":"新插画会加入图库，当前背景保持不变",13,White));
            Add(cover,Pad(name,25));
            var adjust=ActionBtn("\uE7A8","调整构图",()=>EditPicture(artwork));
            adjust.HorizontalAlignment=H.Right;adjust.VerticalAlignment=V.Bottom;
            adjust.ToolTip="为总览和 MINI 分别调整图片位置与缩放";
            AutomationProperties.SetName(adjust,"调整构图");Add(cover,Pad(adjust,0,0,16,14));
            Add(wrap,cover);
            var note=T("",12,Muted);
            var right=Row();
            if(pages>1){
                var previous=Btn(I("\uE76B",12),delegate{galleryPage--;Navigate(6);},Ice);
                var next=Btn(I("\uE76C",12),delegate{galleryPage++;Navigate(6);},Ice);
                previous.IsEnabled=galleryPage>0;next.IsEnabled=galleryPage+1<pages;
                Add(right,Pad(previous,14));Add(right,Pad(T((galleryPage+1)+" / "+pages,12,Ink,true,Mono),10,0,10));Add(right,next);
            }
            Watch(delegate{
                run.IsEnabled=!checkingArt;load.IsEnabled=!importing&&!loadingEditor;
                note.Text=importing||loadingEditor||(!checkingArt&&galleryMessage!="")?galleryMessage:
                    galleryLocal?"支持多选和拖入，图片仅保存在这台电脑上":ArtworkStatus();
                note.ToolTip=note.Text;
            });
            var tabs=GridOf("a * a");tabs.Height=56;
            var auto=Switch("自动更新插画",p.AutoArtwork,AutoArtwork);
            auto.ToolTip="每 6 小时检查官网插画，关闭后仍可手动更新。";
            Add(right,Pad(Row(T("自动更新",13,Ink,true),Pad(auto,8)),12));
            Add(tabs,Row(GalleryTab(false,official.Count),Pad(GalleryTab(true,personal.Count),4)));
            note.TextAlignment=TextAlignment.Right;
            Add(tabs,Pad(note,14),1);Add(tabs,right,2);Add(wrap,tabs);
            if(entries.Count==0){Add(wrap,EmptyAlbum());return wrap;}
            var grid=new UniformGrid{Columns=4};
            int start=galleryPage*PerPage;
            for(int i=start;i<Math.Min(start+PerPage,entries.Count);i++){
                var item=entries[i];
                Artwork thumb;
                if(!thumbnails.TryGetValue(item.Id,out thumb)&&!item.IsLocal){
                    try{
                        thumb=item.Image!=null?item:item.Open(item.Included==0||item.Included==4?920:620);
                        if(thumb.Image.PixelWidth<=920)thumbnails[item.Id]=thumb;
                    }catch(Exception){thumb=null;}
                }
                var card=GalleryCard(item,thumb);
                Add(grid,Pad(card,0,0,12,12));
            }
            Add(wrap,Pad(grid,0,0,-12));
            Add(wrap,Pad(T(galleryLocal?"点击图片可预览和调整构图。移除图库副本不会删除原文件。":"旧版使用官方公告封面。已收录的插画可离线使用，更新不会清除历史版本。",12,Muted),0,2,0,6));
            return wrap;
        }

        FrameworkElement GalleryCard(Artwork item,Artwork thumbnail){
            bool current=item.Id==artwork.Id;
            bool latest=item.Id==latestArtwork.Id;
            var tile=GridOf("*","135 50");tile.ClipToBounds=true;
            var photo=GridOf("*");photo.ClipToBounds=true;
            if(thumbnail!=null)photo.Background=thumbnail.Cover(false,true);
            else if(item.IsLocal)photo.Background=Dark;
            else{photo.Background=Dark;var error=T("图片不可用",13,White);error.HorizontalAlignment=H.Center;Add(photo,error);}
            RenderOptions.SetBitmapScalingMode(photo,BitmapScalingMode.HighQuality);
            var tag=Box(B("#E21A1D20"),Pad(T(item.Tag,12,White,true,Mono),9,0,9),22);
            tag.VerticalAlignment=V.Top;tag.HorizontalAlignment=H.Left;
            Add(photo,Pad(tag,9,9));
            if(latest){
                var key=Box(Yellow,Pad(T("最新",12,Ink,true),8,0,8),22);
                key.VerticalAlignment=V.Top;key.HorizontalAlignment=H.Right;
                Add(photo,Pad(key,0,9,9));
            }
            Add(tile,photo);
            var caption=GridOf("* a");caption.Background=current?Ink:Ice;
            Add(caption,Pad(T(item.Title,14,current?White:Ink,true),12,0,4));
            if(current)Add(caption,Pad(Row(I("\uE73E",13,Yellow),Pad(T("使用中",12,Yellow,true),5)),2,0,12),1);
            else Add(caption,Pad(I("\uE76C",12,Muted),5,0,13),1);
            Add(tile,caption,0,1);
            var button=Btn(tile,delegate{if(item.IsLocal)EditPicture(item);else ChooseBackground(item,false);},Ghost,null,189,0);
            button.HorizontalContentAlignment=H.Stretch;button.VerticalContentAlignment=V.Stretch;
            button.BorderThickness=new Thickness(2);button.BorderBrush=current?Yellow:Ghost;
            button.IsEnabled=thumbnail!=null;
            if(item.IsLocal){
                button.ToolTip=item.Title+"   ·   点击预览和调整构图";
                AutomationProperties.SetName(button,"预览本地图片 "+item.Title);
                var group=GridOf("*");Add(group,button);
                var remove=Btn(I("\uE74D",13,White),()=>RemovePicture(item),B("#CF161A1C"),White,26,7);
                remove.HorizontalAlignment=H.Right;remove.VerticalAlignment=V.Top;
                remove.ToolTip="移除图库副本，保留原文件";
                AutomationProperties.SetName(remove,"移除图片 "+item.Title);Add(group,Pad(remove,0,11,11));
                if(thumbnail==null)photo.Loaded+=delegate{if(!button.IsEnabled)LoadLocalThumb(item,photo,button);};
                return group;
            }
            button.ToolTip=item.Title+"   /   "+(item.IsPoster?"官方公告封面":"官网主视觉")+
              (current&&!FollowingArtwork?"   ·   已固定":"   ·   点击固定为背景");
            AutomationProperties.SetName(button,"固定插画 "+item.Tag+" "+item.Title);
            return button;
        }
    }
}
