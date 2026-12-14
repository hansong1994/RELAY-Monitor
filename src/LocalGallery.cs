using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        bool galleryLocal,importing;
        readonly SemaphoreSlim pictureReader=new SemaphoreSlim(1);
        void PickLocalPictures(){
            if(importing||loadingEditor||closing||page!=6)return;
            var picker=new Microsoft.Win32.OpenFileDialog{
                Title="选择本地图片，可多选",CheckFileExists=true,Multiselect=true,
                Filter="图片文件|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.webp|所有文件|*.*"
            };
            try{if(picker.ShowDialog(this)==true)ImportPictures(picker.FileNames);}
            catch(Exception){galleryMessage="无法打开选图窗口，可直接将图片拖到图库";RefreshUI();}
        }
        void EnablePictureDrop(FrameworkElement target){
            target.AllowDrop=true;
            target.PreviewDragOver+=(s,e)=>{
                e.Effects=!importing&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
                e.Handled=true;
            };
            target.PreviewDrop+=(s,e)=>{
                e.Handled=true;
                try{
                    var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                    if(files!=null&&!importing)ImportPictures(files);
                }catch(Exception){galleryMessage="无法读取拖入的图片，请使用导入按钮";RefreshUI();}
            };
        }

        static string LocalError(Exception ex){
            if(ex is InvalidDataException&&ex.Message.Length<=72)return ex.Message.TrimEnd('。');
            if(ex is UnauthorizedAccessException)return "没有读取图片或写入图库的权限";
            if(ex is FileNotFoundException)return "找不到图片文件";
            if(ex is IOException)return "无法读写文件，请检查文件占用和剩余空间";
            return "图片无法解码，请尝试 JPG 或 PNG";
        }
        async void ImportPictures(string[] files){
            await ImportLocalFiles(files);
        }
        async Task ImportLocalFiles(string[] files){
            if(importing||loadingEditor||files.Length==0||closing)return;
            importing=true;galleryMessage="正在导入图片…";RefreshUI();
            Artwork first=null;
            int bad=0,processed=0;
            string error=null;
            var ids=new HashSet<string>();
            try{
                foreach(var file in files){
                    if(closing)return;
                    await pictureReader.WaitAsync();
                    try{
                        var item=await Task.Run(()=>Artwork.ImportLocal(file));
                        if(first==null)first=item;
                        ids.Add(item.Id);
                        thumbnails.Remove(item.Id);
                    }catch(Exception ex){bad++;if(error==null)error=LocalError(ex);}
                    finally{pictureReader.Release();}
                    galleryMessage="正在导入  "+(++processed)+" / "+files.Length;
                    if(page==6)RefreshUI();
                }
            }finally{importing=false;}
            if(closing)return;
            if(first==null){
                galleryMessage=(error??"无可用图片")+"，原背景未更改";
                Notify(galleryMessage);if(page==6)RefreshUI();return;
            }
            galleryMessage="已收录 "+ids.Count+" 张本地图片"+(bad>0?"，跳过 "+bad+" 张":"");
            if(page!=6){Notify(galleryMessage);return;}
            galleryLocal=true;
            galleryPage=Math.Max(0,Artwork.LocalEntries().FindIndex(a=>a.Id==first.Id))/PerPage;
            EditPicture(first,bad>0?galleryMessage+"  ·  "+error:ids.Count>1?galleryMessage+"，正在预览第一张":"");
        }
        void RemovePicture(Artwork item){
            if(!item.IsLocal||importing||loadingEditor)return;
            bool active=artwork.Id==item.Id;
            var prompt="从图库移除「"+item.Title+"」及其构图设置？\n\n原始文件会保留。"+(active?"当前背景将恢复跟随最新官方插画。":"");
            if(MessageBox.Show(this,prompt,"移除本地图片",MessageBoxButton.YesNo,MessageBoxImage.Question,
                MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{DeleteCopy(item);}
            catch(Exception){galleryMessage="无法移除图库副本，请检查文件权限";RefreshUI();}
        }
        void DeleteCopy(Artwork item){
            if(!item.IsLocal)return;
            item.RemoveLocal();
            p.Frames.Remove(item.FrameKey(false));p.Frames.Remove(item.FrameKey(true));
            thumbnails.Remove(item.Id);
            if(artwork.Id==item.Id){p.PinnedArtwork="";ApplyArtwork(latestArtwork);}
            galleryMessage="已移除图库副本，原文件已保留";
            Save();Navigate(6,true);
        }

        Button GalleryTab(bool local,int count){
            string name=local?"本地图片":"官方插画";
            var selected=galleryLocal==local;
            var text=Row(T(name,14,selected?White:Ink,true),Pad(T(count.ToString("00"),12,selected?Yellow:Muted,true,Mono),10));
            var button=Btn(text,delegate{
                if(galleryLocal==local)return;
                galleryLocal=local;galleryPage=0;galleryMessage="";Navigate(6);
            },selected?Ink:Ice);
            AutomationProperties.SetName(button,name);
            return button;
        }

        FrameworkElement EmptyAlbum(){
            var group=Stack();group.VerticalAlignment=V.Center;group.HorizontalAlignment=H.Center;
            var glyph=I("\uEB9F",35);glyph.HorizontalAlignment=H.Center;Add(group,glyph);
            Add(group,Pad(T("将图片拖到这里，或点击选择文件",18,Ink,true),0,16,0,8));
            var hints=T("JPG  /  PNG  /  BMP  /  WebP    ·    单张 ≤ 32 MiB",12,Muted);
            hints.HorizontalAlignment=H.Center;Add(group,hints);
            var b=Btn(group,PickLocalPictures,Ice,null,295);
            AutomationProperties.SetName(b,"选择本地图片");
            return b;
        }

        async void LoadLocalThumb(Artwork item,Grid photo,Button button){
            await pictureReader.WaitAsync();
            try{
                if(!photo.IsLoaded||closing)return;
                Artwork picture;
                if(!thumbnails.TryGetValue(item.Id,out picture))picture=await Task.Run(()=>item.Open(550));
                if(!photo.IsLoaded||closing)return;
                thumbnails[item.Id]=picture;
                photo.Background=picture.Cover(false,true);
                button.IsEnabled=true;
            }catch(Exception){
                var error=T("图片不可用",13,White);error.HorizontalAlignment=H.Center;Add(photo,error);
            }finally{pictureReader.Release();}
        }
    }
}
