using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Relay
{
    public sealed class AvatarCrop
    {
        public double X=.5,Y=.5;
        public int Zoom=100;
        static double Guard(double n,double width){
            if(double.IsInfinity(n)||double.IsNaN(n))n=.5;
            return Math.Max(width*.5,Math.Min(1-width*.5,n));
        }
        internal Rect View(BitmapSource bitmap){
            Zoom=Prefs.Clamp(Zoom,100,400);
            double side=Math.Min(bitmap.PixelWidth,bitmap.PixelHeight)*100.0/Zoom;
            double w=side/bitmap.PixelWidth,h=side/bitmap.PixelHeight;
            X=Guard(X,w);Y=Guard(Y,h);
            return new Rect(X-w*.5,Y-h*.5,w,h);
        }
    }

    internal partial class Main
    {
        const string InitialAvatar="sweetpie";
        List<OperatorAvatar> avatarRoster;
        readonly ImageBrush avatarInk=new ImageBrush{Stretch=Stretch.Fill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,
            ViewboxUnits=BrushMappingMode.RelativeToBoundingBox};
        string avatarKey,avatarName,avatarEnglish,avatarResult,avatarProblem;
        AvatarCrop avatarCrop;
        readonly DispatcherTimer avatarTimer=new DispatcherTimer(DispatcherPriority.Background);
        CancellationTokenSource avatarRequest;
        bool importingFaces,avatarLocal;
        int avatarFailures;
        Action redrawFaces;
        List<OperatorAvatar> Roster{
            get{
                if(avatarRoster==null)avatarRoster=OfficialAvatars.All();
                return avatarRoster;
            }
        }
        static bool LocalKey(string key){return key!=null&&key.StartsWith("local-",StringComparison.Ordinal);}
        static string DisplayName(OperatorAvatar entry){
            if(entry.Key=="endministrator1")return "管理员 · 女";
            if(entry.Key=="endministrator2")return "管理员 · 男";
            return entry.Name;
        }
        static BitmapSource FaceImage(OperatorAvatar entry){
            try{return entry.Load();}catch(Exception){return null;}
        }
        bool SetPortrait(string key){
            var entry=LocalKey(key)?null:Roster.Find(a=>a.Key==key);
            BitmapSource source=entry!=null?FaceImage(entry):LocalKey(key)?LocalAvatars.Load(key):null;
            if(source==null)return false;
            avatarKey=p.IslandAvatar=key;
            avatarName=entry!=null?DisplayName(entry):LocalAvatars.Name(key)??"本地头像";
            avatarEnglish=entry!=null?entry.Codename:"LOCAL";
            avatarInk.ImageSource=source;
            if(!p.AvatarCrops.TryGetValue(key,out avatarCrop)||avatarCrop==null)avatarCrop=new AvatarCrop();
            FrameAvatar(false);
            return true;
        }
        void PaintAvatar(){
            if(avatarKey!=p.IslandAvatar||avatarInk.ImageSource==null){
                if(!SetPortrait(p.IslandAvatar)){
                    if(!SetPortrait(InitialAvatar)&&!Roster.Any(a=>SetPortrait(a.Key)))return;
                    avatarProblem="原先的头像不可用，已切换到内置头像。";
                    Changed();
                }
            }
            SyncShownPortrait();
        }
        void FrameAvatar(bool save=true){
            if(avatarInk.ImageSource==null)return;
            avatarInk.Viewbox=avatarCrop.View((BitmapSource)avatarInk.ImageSource);
            if(save){p.AvatarCrops[avatarKey]=avatarCrop;SyncShownPortrait();Changed();}
        }
        void PickPortrait(string key){
            if(!SetPortrait(key)){Notify("头像无法读取，已保留原图");return;}
            ForgetRandomPortrait();PaintAvatar();Changed();
        }
        internal void OpenAvatars(){OpenPortraits(10);}
        void OpenPortraits(int from){
            avatarReturn=from;
            PaintAvatar();avatarLocal=LocalKey(avatarKey);
            Navigate(11);
        }
        void LeaveAvatarPage(){redrawFaces=null;}
        static Border FaceTile(Brush photo,double size){
            var tile=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.5),Background=photo};
            RenderOptions.SetBitmapScalingMode(tile,BitmapScalingMode.HighQuality);
            return tile;
        }
        Button AvatarButton(){
            PaintAvatar();
            var b=Btn(Row(FaceTile(ShownAvatarInk,25),Pad(T("更换头像",13,Ink,true),8)),OpenAvatars,Yellow,Ink,34,10);
            AutomationProperties.SetName(b,"更换头像");
            portraitChanged=()=>b.ToolTip="当前头像 · "+ShownAvatarName;portraitChanged();return b;
        }
        void StartAvatarChecks(){
            avatarTimer.Tick+=delegate{avatarTimer.Stop();CheckAvatars(false);};
            ScheduleAvatars(WaitForArtwork(p.AvatarCheckedUtc,DateTime.UtcNow)+TimeSpan.FromSeconds(4));
        }
        void ScheduleAvatars(TimeSpan delay){
            avatarTimer.Stop();
            if(test||closing||!p.AutoAvatars||avatarRequest!=null)return;
            avatarTimer.Interval=delay;avatarTimer.Start();
        }
        void StopAvatars(){
            avatarTimer.Stop();if(avatarRequest!=null)avatarRequest.Cancel();
        }
        string AvatarStatus(){
            if(importingFaces)return "正在导入本地图片…";
            if(avatarRequest!=null)return "正在检查官网干员名单…";
            if(!string.IsNullOrEmpty(avatarProblem))return avatarProblem;
            if(!string.IsNullOrEmpty(avatarResult))return avatarResult;
            if(!p.AutoAvatars)return "仅手动更新";
            if(p.AvatarCheckedUtc<=0||p.AvatarCheckedUtc>DateTime.UtcNow.Ticks)return "每 6 小时检查官网";
            return "上次检查 "+new DateTime(p.AvatarCheckedUtc,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm");
        }
        void CheckAvatars(bool manual){
            if(avatarRequest!=null||closing||(!manual&&!p.AutoAvatars))return;
            avatarTimer.Stop();avatarProblem=avatarResult=null;
            var request=avatarRequest=new CancellationTokenSource();
            if(IsVisible)RefreshUI();
            ThreadPool.QueueUserWorkItem(delegate{
                Exception issue=null;int count=0;List<OperatorAvatar> next=null;
                try{count=OfficialAvatars.Update(manual,request.Token);next=OfficialAvatars.All();}
                catch(Exception e){issue=e;}
                if(Dispatcher.HasShutdownStarted){request.Dispose();return;}
                Dispatcher.BeginInvoke(new Action(delegate{
                    bool cancelled=request.IsCancellationRequested;
                    request.Dispose();avatarRequest=null;
                    if(closing)return;
                    if(issue==null){
                        avatarRoster=next;
                        avatarFailures=0;p.AvatarCheckedUtc=DateTime.UtcNow.Ticks;
                        avatarResult=count>0?"已新增 "+count+" 个官方头像":"官方头像已是最新";
                        if(!LocalKey(avatarKey)&&avatarKey!=null){SetPortrait(p.IslandAvatar);SyncShownPortrait();}
                        Changed();ScheduleAvatars(ArtInterval);
                        if(redrawFaces!=null)redrawFaces();
                    }else if(!cancelled){
                        avatarFailures++;
                        avatarProblem="官网更新失败，已保留现有头像";
                        ScheduleAvatars(TimeSpan.FromMinutes(avatarFailures==1?15:60));
                    }else ScheduleAvatars(TimeSpan.FromSeconds(4));
                    if(manual&&!cancelled)Notify(avatarProblem??avatarResult);
                    if(IsVisible)RefreshUI();
                }));
            });
        }

        void BrowseFaces(){
            if(importingFaces)return;
            var dialog=new OpenFileDialog{Title="导入灵动岛头像",Multiselect=true,CheckFileExists=true,
                Filter="头像图片|*.png;*.jpg;*.jpeg;*.bmp;*.webp|所有文件|*.*"};
            if(dialog.ShowDialog(this)==true)ImportFaces(dialog.FileNames);
        }
        void ImportFaces(string[] paths){
            if(importingFaces||closing||paths==null||paths.Length==0)return;
            importingFaces=true;avatarProblem=avatarResult=null;
            var original=p.IslandAvatar;
            if(IsVisible)RefreshUI();
            ThreadPool.QueueUserWorkItem(delegate{
                string first=null,reason=null;int good=0,bad=0;
                foreach(string path in paths){
                    try{
                        var id=LocalAvatars.Import(path);
                        if(first==null)first=id;good++;
                    }catch(Exception e){
                        bad++;reason=e is InvalidDataException?e.Message:"图片无法读取或保存";
                    }
                }
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    importingFaces=false;if(closing)return;
                    if(first!=null){
                        shuffleLocalIds=null;
                        if(p.IslandAvatar==original)PickPortrait(first);
                        avatarResult="已导入 "+good+" 张"+(bad>0?"，跳过 "+bad+" 张":"");
                        if(page==11){avatarLocal=true;Navigate(11,true);}
                        else if(page==10)Navigate(10,true);
                    }else avatarProblem=reason??"未导入图片";
                    Notify(avatarProblem??avatarResult);if(IsVisible)RefreshUI();
                }));
            });
        }
        void RemoveAvatar(string id){
            if(!LocalKey(id)||importingFaces)return;
            if(MessageBox.Show(this,"从头像库移除这张图片？本地原文件会保留。","移除本地头像",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{
                LocalAvatars.Remove(id);shuffleLocalIds=null;
                if(ShownAvatarKey==id){ForgetRandomPortrait();SyncShownPortrait();}else shuffleRevision++;
                p.AvatarCrops.Remove(id);
                if(p.IslandAvatar==id)PickPortrait(InitialAvatar);
                Changed();avatarResult="已移除本地副本";avatarProblem=null;
                Navigate(11,true);
            }catch(Exception){Notify("无法移除头像，请检查文件是否被占用");}
        }
    }
}
