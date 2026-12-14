using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Forms=System.Windows.Forms;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay {
    internal partial class Main {
        static string SongTime(long ms){
            return ms<0?"--:--":(ms/60000).ToString("00")+":"+(ms/1000%60).ToString("00");
        }
        FrameworkElement LyricSettings(){
            var wrap=Pad(Stack(),24,0,24,18);
            var retry=ActionBtn("\uE72C","重新匹配",FetchLyrics);
            AutomationProperties.SetName(retry,"重新匹配歌词");
            Add(wrap,PageHeading("网易云歌词","LYRICS",Row(retry,Pad(BackButton(10),9))));
            var banner=new Grid{Height=145,ClipToBounds=true,Background=Ink};
            var art=Box(artwork.Cover(false,true));art.Margin=new Thickness(-18);
            art.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=12};
            Add(banner,art);Add(banner,Box(new LinearGradientBrush(Color.FromArgb(213,17,20,22),Color.FromArgb(95,19,23,26),0)));
            Add(banner,Box(Contours.TaskbarTexture)).Opacity=.28;
            var top=GridOf("* 375");Add(banner,Pad(top,25,0,25));
            var info=Stack();info.VerticalAlignment=V.Center;
            Add(info,Row(Box(Yellow,null,7,7),Pad(T("网易云音乐   /   NOW PLAYING",12,White,true),8)));
            var title=T("",23,White,true);
            var artist=T("",14,Paper);
            Add(info,Pad(title,0,10,4,4));Add(info,artist);Add(top,Pad(info,0,0,12));
            var pair=Stack();pair.VerticalAlignment=V.Center;
            var islandSample=new IslandFace();islandSample.Surface.Set(p);islandSample.Surface.Preview(art);islandSample.SetAvatar(ShownAvatarInk);
            Add(pair,islandSample);
            lyricPreview=new LyricFace();lyricPreview.Surface.Set(p);lyricPreview.Surface.Preview(art);Add(pair,Pad(lyricPreview,0,5));
            Add(top,pair,1);
            Add(wrap,PanelOf(banner,false,0));
            var columns=GridOf("* 14 *");var left=Stack();var right=Stack();
            Add(left,Topline("播放联动","PLAYBACK"));
            Add(left,SettingRow("在灵动岛下方显示歌词",Switch("显示网易云歌词",p.IslandLyrics,v=>{
                p.IslandLyrics=v;if(v&&!p.IslandOn)p.IslandOn=true;Changed();ConfigureIsland();Navigate(18,true);
            }),"暂停或退出网易云时自动收起。",55));
            if(!p.IslandOn&&p.IslandLyrics){
                Add(left,Pad(ActionBtn("\uE768","开启灵动岛",()=>{p.IslandOn=true;Changed();ConfigureIsland();Navigate(18,true);},true),0,2,0,8));
            }
            Add(left,SettingRow("联网匹配网易云歌词",Switch("联网匹配网易云歌词",p.OnlineLyrics,v=>{
                p.OnlineLyrics=v;Changed();FetchLyrics();RenderLyrics();
            }),"仅向网易云发送当前歌名、歌手和歌曲编号。",55));
            Add(left,SettingRow("显示译文",Switch("显示歌词译文",p.TranslateLyrics,v=>{p.TranslateLyrics=v;Changed();RenderLyrics();}),"有译文时显示在原文下方。",55));
            Add(left,Pad(Line(),0,10,0,2));
            var folderTitle=T(p.LyricFolder.Length==0?"未选择本地目录":p.LyricFolder,12,Muted);
            folderTitle.ToolTip=p.LyricFolder;
            var pick=Btn("选择文件夹",delegate{
                using(var dlg=new Forms.FolderBrowserDialog{Description="选择本机 LRC 歌词文件夹",ShowNewFolderButton=false}){
                    if(dlg.ShowDialog()!=Forms.DialogResult.OK)return;
                    if(dlg.SelectedPath.StartsWith(@"\\")||new System.IO.DriveInfo(System.IO.Path.GetPathRoot(dlg.SelectedPath)).DriveType==System.IO.DriveType.Network){
                        Notify("请选择本机磁盘上的歌词目录");return;
                    }
                    p.LyricFolder=dlg.SelectedPath;Changed();FetchLyrics();Navigate(18,true);
                }
            },White,Ink,28,10,12);
            var clear=Btn("清除",()=>{p.LyricFolder="";Changed();FetchLyrics();Navigate(18,true);},White,Ink,28,9,12);
            clear.IsEnabled=p.LyricFolder.Length>0;
            Add(left,Topline("本地歌词","LRC",Row(pick,Pad(clear,5))));
            Add(left,folderTitle);
            Action<StackPanel,string> note=(panel,str)=>{
                var label=T(str,12,Muted);label.TextWrapping=TextWrapping.Wrap;label.LineHeight=20;Add(panel,Pad(label,0,7));
            };
            note(left,"优先读「歌手 - 歌名.lrc」或「歌名.lrc」。同名 .zh.lrc 可作译文。启用联网时还会查询缺少的歌曲时长。");
            var autoSync=Btn("恢复自动",delegate{songClock.Automatic();nextRead=0;RenderLyrics();},White,Ink,27,9,12);
            AutomationProperties.SetName(autoSync,"恢复自动校准");
            var status=T("",12,Muted,true);Add(right,Topline("歌词同步","SYNC",autoSync));
            Add(right,status);
            var elapsed=T("",14,Ink,true,Din);var total=T("",14,Ink,true,Din);total.TextAlignment=TextAlignment.Right;
            var track=GridOf("55 * 55");track.Height=45;
            var progress=new Slider{Minimum=0,Maximum=1,SmallChange=1000,LargeChange=5000,IsMoveToPointEnabled=true,VerticalAlignment=V.Center};
            AutomationProperties.SetName(progress,"对齐歌词进度");
            bool drawing=false;
            progress.ValueChanged+=delegate{
                if(!drawing&&progress.IsEnabled&&songClock.Song!=null){
                    songClock.Align((long)progress.Value,CloudPlayback.Now);RenderLyrics();
                }
            };
            Add(track,elapsed);Add(track,progress,1);Add(track,total,2);Add(right,track);
            note(right,"拖动只调整本曲歌词，切歌后恢复自动同步。");
            Add(right,Pad(Line(),0,12,0,6));
            Add(right,SettingRow("读取网易云进度条",Switch("读取网易云进度条",p.CalibrateLyrics,v=>{
                p.CalibrateLyrics=v;Changed();nextRead=0;
            }),"系统未提供时间轴时，按主窗口进度校时。",54));
            note(right,"只在本机分析网易云完整窗口的进度条，不保存画面。若正在使用迷你模式，请展开主窗口校准，或等待下一首自动同步。");
            Add(right,Pad(Line(),0,12,0,12));
            var offset=Slide(p.LyricOffset,-10000,10000,100," ms",v=>{p.LyricOffset=v;RenderLyrics();},165);
            var offsetSlider=(Slider)((StackPanel)offset).Children[0];
            ((TextBlock)((StackPanel)offset).Children[1]).Width=89;
            AutomationProperties.SetName(offsetSlider,"歌词偏移");
            Add(right,SettingRow("时间偏移",offset,null,37));
            var reset=Btn("归零",()=>offsetSlider.Value=0,White,Ink,27,10,12);
            Add(right,SettingRow("正值提前，负值延后",reset,null,39));
            Add(columns,PanelOf(left,false,16));Add(columns,PanelOf(right,false,16),2);
            Add(wrap,Pad(columns,0,13));
            note(wrap,"只跟随网易云音乐 Windows 客户端。无可用歌词时显示歌名和歌手。不会上传本地歌词或保存播放记录。");
            lyricChanged=delegate{
                var item=songClock.Song;
                title.Text=item==null?(!p.IslandLyrics?"同步歌词已关闭":!p.IslandOn?"灵动岛已关闭":"等待播放"):item.Title;
                title.ToolTip=title.Text;
                artist.Text=item==null?"在网易云音乐中播放歌曲":item.Artist;
                retry.IsEnabled=item!=null&&item.Playing&&lookupLyrics==null;
                var duration=songClock.Duration;
                long pos=songClock.Position(CloudPlayback.Now);
                status.Text=item==null?(readErrors>0?"暂时无法读取系统媒体信息":"未检测到正在播放的歌曲"):!item.Playing?"已暂停":
                    lyricStatus+"  ·  "+(songClock.Known?songClock.Source:"等待校准进度");
                status.ToolTip=status.Text;
                drawing=true;
                progress.IsEnabled=item!=null;
                autoSync.IsEnabled=songClock.Manual;
                progress.Maximum=duration>0?duration:Math.Max(600000,pos+1000);
                if(!progress.IsMouseCaptureWithin)progress.Value=Math.Max(0,Math.Min(progress.Maximum,pos));
                elapsed.Text=SongTime(pos);total.Text=SongTime(duration>0?duration:-1);drawing=false;
            };
            Action render=delegate{islandSample.Display(IslandReading.From(islandKey??"cpu",current,islandPower,paused,failed),true);};
            Watch(render);render();RenderLyrics();
            return wrap;
        }
    }
}
