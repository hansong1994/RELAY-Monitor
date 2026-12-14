using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal partial class Main
    {
        // Keep the editable, fixed portrait separate from the live portrait.
        // In particular, a cycle must never retarget a drag or a delete button.
        readonly Random portraitRandom=new Random();
        readonly ImageBrush shuffledInk=new ImageBrush{Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox};
        string randomPortraitKey,randomPortraitName;
        List<string> shuffleLocalIds;
        int shuffleRevision;
        bool startShuffleDone;
        Action portraitChanged;

        bool ShuffleEnabled{get{return p.RandomAvatarOnStart||p.RandomAvatarOnCycle;}}
        string ShownAvatarKey{get{return randomPortraitKey??avatarKey;}}
        string ShownAvatarName{get{return randomPortraitName??avatarName;}}
        ImageBrush ShownAvatarInk{get{return ShuffleEnabled?shuffledInk:avatarInk;}}
        void ForgetRandomPortrait(){
            ++shuffleRevision;
            randomPortraitKey=randomPortraitName=null;
            shuffledInk.ImageSource=null;
        }
        void SyncShownPortrait(){
            if(ShuffleEnabled&&(randomPortraitKey==null||randomPortraitKey==avatarKey)){
                shuffledInk.ImageSource=avatarInk.ImageSource;shuffledInk.Viewbox=avatarInk.Viewbox;
            }
            if(island!=null)island.Face.SetAvatar(ShownAvatarInk);
            if(islandPreview!=null)islandPreview.SetAvatar(ShownAvatarInk);
            if(portraitChanged!=null)portraitChanged();
        }
        void StartAvatarShuffle(){
            if(startShuffleDone)return;
            startShuffleDone=true;
            if(!p.RandomAvatarOnStart)return;
            PaintAvatar();ShufflePortrait(true);
        }
        void DisplayRandomPortrait(string key,string name,BitmapSource pixels,bool startup){
            AvatarCrop crop;
            if(!p.AvatarCrops.TryGetValue(key,out crop)||crop==null)crop=new AvatarCrop();
            randomPortraitKey=key;randomPortraitName=name;
            shuffledInk.ImageSource=pixels;
            shuffledInk.Viewbox=crop.View(pixels);
            if(startup){p.LastStartPortrait=key;Changed();}
            SyncShownPortrait();
        }
        void ShufflePortrait(bool startup){
            if(closing||!ShuffleEnabled)return;
            int ticket=++shuffleRevision;
            var pool=new List<string>();
            if(p.RandomAvatarSource!=1)pool.AddRange(Roster.Select(a=>a.Key));
            if(p.RandomAvatarSource!=0){
                if(shuffleLocalIds==null)shuffleLocalIds=LocalAvatars.All().ToList();
                pool.AddRange(shuffleLocalIds);
            }
            if(pool.Count>1){
                string skip=startup&&pool.Contains(p.LastStartPortrait)?p.LastStartPortrait:ShownAvatarKey;
                pool.Remove(skip);
            }
            TryPortrait(pool,startup,ticket);
        }
        void TryPortrait(List<string> pool,bool startup,int ticket){
            while(pool.Count>0){
                int index=portraitRandom.Next(pool.Count);
                string key=pool[index];pool.RemoveAt(index);
                if(key==ShownAvatarKey&&pool.Count==0&&!startup)return;
                if(!LocalKey(key)){
                    var op=Roster.Find(a=>a.Key==key);
                    if(op==null)continue;
                    var pixels=FaceImage(op);
                    if(pixels==null)continue;
                    DisplayRandomPortrait(key,DisplayName(op),pixels,startup);
                    return;
                }
                // Local images can be much larger than the built-in portraits.
                // Discard late decodes after a new cycle, import, or manual pick.
                ThreadPool.QueueUserWorkItem(delegate{
                    var source=LocalAvatars.Load(key);
                    string name=source==null?null:LocalAvatars.Name(key);
                    if(Dispatcher.HasShutdownStarted)return;
                    Dispatcher.BeginInvoke(new Action(delegate{
                        if(closing||ticket!=shuffleRevision)return;
                        if(source!=null){DisplayRandomPortrait(key,name??"本地头像",source,startup);return;}
                        if(shuffleLocalIds!=null)shuffleLocalIds.Remove(key);
                        TryPortrait(pool,startup,ticket);
                    }));
                });
                return;
            }
        }
        FrameworkElement ShuffleOptions(){
            var row=GridOf("a * * a");row.Height=47;
            Add(row,Pad(Row(Box(Yellow,null,16,4),Pad(T("随机头像",15,Ink,true),10)),0,0,12));
            Action update=delegate{
                if(!ShuffleEnabled||!p.RandomAvatarOnCycle&&randomPortraitKey!=p.LastStartPortrait)ForgetRandomPortrait();
                SyncShownPortrait();Changed();
            };
            const string launch="每次启动软件时随机",cycle="每次轮播时随机";
            var first=Switch(launch,p.RandomAvatarOnStart,v=>{p.RandomAvatarOnStart=v;update();});
            first.ToolTip="下次启动 RELAY 时随机选择一次，打开设置或重新显示灵动岛不会触发。";
            var every=Switch(cycle,p.RandomAvatarOnCycle,v=>{p.RandomAvatarOnCycle=v;update();});
            every.ToolTip="自动或手动切换监测项目时随机更换头像。暂停或固定显示单项时保持不变。";
            var onStart=Row(T(launch,13,Ink,true),Pad(first,11));
            var onCycle=Row(T(cycle,13,Ink,true),Pad(every,11));
            onStart.HorizontalAlignment=onCycle.HorizontalAlignment=HorizontalAlignment.Center;
            Add(row,onStart,1);Add(row,onCycle,2);
            var source=new ComboBox{ItemsSource=new[]{"官方干员","本地头像","全部头像"},Width=110,Height=29,
                SelectedIndex=p.RandomAvatarSource,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13};
            AutomationProperties.SetName(source,"随机范围");
            source.ToolTip="只从所选范围抽取。仅一张时保留该图，没有可用图片时使用固定头像。";
            source.SelectionChanged+=delegate{
                if(source.SelectedIndex<0)return;
                p.RandomAvatarSource=source.SelectedIndex;shuffleLocalIds=null;
                ForgetRandomPortrait();SyncShownPortrait();Changed();
            };
            Add(row,Row(T("随机范围",13,Muted),Pad(source,10)),3);
            return PanelOf(Pad(row,15,0,15),false,0);
        }
    }
}
