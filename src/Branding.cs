using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;

namespace Relay
{
    internal partial class Main
    {
        readonly Image customMark=new Image{Width=38,Height=38,Stretch=Stretch.Uniform,Visibility=Visibility.Collapsed};
        FrameworkElement defaultMark;
        System.Drawing.Icon appShellIcon;
        BitmapSource localAppPicture,appPicture;
        ImageBrush appPictureBrush;
        Action refreshBrand;
        bool iconDirty,iconChanged;
        byte[] iconBytes;

        static Color HexToColor(string hex){
            return Color.FromRgb(Convert.ToByte(hex.Substring(0,2),16),Convert.ToByte(hex.Substring(2,2),16),Convert.ToByte(hex.Substring(4,2),16));
        }
        static Color Wash(Color c,double ratio){
            return Color.FromRgb((byte)(c.R+(255-c.R)*ratio),(byte)(c.G+(255-c.G)*ratio),(byte)(c.B+(255-c.B)*ratio));
        }
        Color MiniPaper(){return p.MiniTint?Fog.Color:Color.FromRgb(245,247,247);}
        void ApplyPalette(){
            // Keep the dark text readable, including on very deep user colours.
            Color tone=HexToColor(p.PanelBase);
            Color paper=tone;
            for(int i=1;i<=14&&LogoIcon.Luminance(paper)<.40;i++)paper=Wash(tone,i*.05);
            Fog.Color=paper;Ice.Color=p.PanelBase=="E2E6E6"?Colors.White:Wash(paper,.83);
            if(mini!=null)mini.SetBase(MiniPaper());
        }
        BitmapSource IconBitmap(int size){
            if(p.AppIconMode!=0)return AppIconArt.Preview(appPictureBrush,logoInk.Color,HexToColor(p.IconBase),p.IconClear,size);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Relay.ico")){
                var frames=new IconBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames;
                var frame=frames.OrderBy(f=>Math.Abs(size-f.PixelWidth)).First();frame.Freeze();return frame;
            }
        }
        void PaintAppIcon(bool edited=false){
            appPicture=null;
            if(p.AppIconMode==2){
                var entry=Roster.Find(a=>a.Key==p.IconOperator);
                if(entry!=null)appPicture=FaceImage(entry);
            }else if(p.AppIconMode==3){
                if(localAppPicture==null)localAppPicture=IconPicture.Load();
                appPicture=localAppPicture;
            }
            if(p.AppIconMode>=2&&appPicture==null){
                p.AppIconMode=0;
                Notify("所选图标不可用，已恢复默认图标");
            }
            appPictureBrush=appPicture==null?null:new ImageBrush(appPicture){
                Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                Viewbox=(p.AppIconMode==3?p.IconCrop:new AvatarCrop()).View(appPicture)
            };
            bool custom=p.AppIconMode!=0;
            defaultMark.Visibility=custom?Visibility.Collapsed:Visibility.Visible;
            customMark.Visibility=custom?Visibility.Visible:Visibility.Collapsed;
            if(custom){
                var picture=IconBitmap(96);
                customMark.Source=picture;Icon=picture;
            }else if(customMark.Source!=null){customMark.Source=null;Icon=null;}
            if(nativeTerminal!=null)nativeTerminal.Icon=Icon;
            iconChanged=true;iconBytes=null;
            iconDirty=custom||edited||File.Exists(Path.Combine(Prefs.Folder,"AppIcon.ico"));
            if(refreshBrand!=null)refreshBrand();
            if(edited)Changed();
        }
        byte[] CurrentIco(){
            if(iconBytes==null)iconBytes=AppIconArt.Encode(appPictureBrush,logoInk.Color,HexToColor(p.IconBase),p.IconClear);
            return iconBytes;
        }
        bool SyncCustomTray(){
            if(!iconChanged)return p.AppIconMode!=0;
            try{
                var next=p.AppIconMode==0?null:AppIconArt.ShellIcon(CurrentIco());
                var old=appShellIcon;
                tray.Icon=next??tintedTrayIcon??trayIcon;
                appShellIcon=next;iconChanged=false;
                if(old!=null)old.Dispose();
                return next!=null;
            }catch(Exception){Notify("托盘图标更新失败，保留当前图标");return true;}
        }
        void SaveShortcutIcon(){
            if(!iconDirty||test)return;
            iconDirty=false;
            string path=Path.Combine(Prefs.Folder,"AppIcon.ico");
            try{
                if(p.AppIconMode==0){
                    int restored=IconLinks.Sync(false);
                    if(restored<0)throw new IOException();
                    if(restored>0&&File.Exists(path))File.Delete(path);
                    return;
                }
                Directory.CreateDirectory(Prefs.Folder);
                var bytes=CurrentIco();
                if(!File.Exists(path)||new FileInfo(path).Length!=bytes.Length||!File.ReadAllBytes(path).SequenceEqual(bytes)){
                    string temp=Path.Combine(Prefs.Folder,Guid.NewGuid().ToString("N")+".tmp");
                    try{
                        File.WriteAllBytes(temp,bytes);
                        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
                    }finally{if(File.Exists(temp))File.Delete(temp);}
                }
                if(IconLinks.Sync(true)<0)throw new IOException();
            }catch(Exception){Notify("未能同步快捷方式，应用内图标仍可使用");}
        }
    }
}
