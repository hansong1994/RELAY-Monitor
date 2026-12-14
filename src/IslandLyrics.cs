using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Relay {
    internal partial class Main {
        IslandWindow lyricWindow;
        LyricFace lyricPreview;
        Action lyricChanged;
        DispatcherTimer lyricTimer;
        CancellationTokenSource musicSession,lookupLyrics;
        SongClock songClock=new SongClock();
        CloudPlayback musicReader;
        LyricTrack lyricTrack;
        bool lyricShown,readingMusic;
        long nextRead,retryLyrics;
        int readErrors;
        string lyricStatus="",lyricLine="",lyricSub="";
        bool lyricTitle;

        void ConfigureLyrics(){
            if(!p.IslandOn||!p.IslandLyrics||closing||test){
                if(musicSession!=null)StopLyrics();
                RenderLyrics();return;
            }
            if(lyricWindow!=null){lyricWindow.Apply(p);if(lyricShown)lyricWindow.Place(p);}
            if(musicSession==null){
                musicSession=new CancellationTokenSource();musicReader=new CloudPlayback();
                lyricTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(95)};
                lyricTimer.Tick+=MusicTick;lyricTimer.Start();
                MusicTick(null,EventArgs.Empty);
            }
            RenderLyrics();
        }
        void StopLyrics(){
            if(lyricTimer!=null){lyricTimer.Stop();lyricTimer.Tick-=MusicTick;lyricTimer=null;}
            if(musicSession!=null){musicSession.Cancel();musicSession.Dispose();musicSession=null;}
            CancelLyrics();
            if(lyricWindow!=null){lyricWindow.Close();lyricWindow=null;}
            songClock=new SongClock();readingMusic=lyricShown=false;
            musicReader=null;lyricLine=lyricSub="";nextRead=0;readErrors=0;
        }
        void CancelLyrics(){
            if(lookupLyrics!=null){lookupLyrics.Cancel();lookupLyrics=null;}
            lyricTrack=null;lyricStatus="";retryLyrics=0;
        }
        async void MusicTick(object sender,EventArgs e){
            if(musicSession==null||closing)return;
            RenderLyrics();
            if(readingMusic||CloudPlayback.Now<nextRead)return;
            var session=musicSession;
            var token=session.Token;
            var reader=musicReader;
            bool calibrate=p.CalibrateLyrics&&!songClock.Manual;
            readingMusic=true;
            try{
                var sample=await Task.Run(()=>reader.Read(calibrate,token),token);
                if(session!=musicSession||closing)return;
                readErrors=0;
                var old=songClock.Song;
                bool changed=songClock.Accept(sample);
                nextRead=CloudPlayback.Now+(sample==null?1750:sample.Playing?400:700);
                if(changed)CancelLyrics();
                if(sample!=null&&sample.Playing&&lookupLyrics==null&&lyricTrack==null&&
                   (changed||old==null||!old.Playing||retryLyrics>0&&CloudPlayback.Now>=retryLyrics))
                    FetchLyrics();
            }catch(Exception){
                if(session!=musicSession)return;
                nextRead=CloudPlayback.Now+1800;
                if(++readErrors>=2){songClock.Accept(null,true);CancelLyrics();}
            }finally{
                if(session==musicSession){readingMusic=false;RenderLyrics();}
            }
        }
        static LyricTrack ReadLocal(string folder,string title,string artist){
            if(String.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder)||folder.StartsWith(@"\\")||title.Length>240)return null;
            try{
                foreach(var file in new[]{artist+" - "+title,title+" - "+artist,title}){
                    if(file.Length>245||file.IndexOfAny(Path.GetInvalidFileNameChars())>=0||file=="."||file=="..")continue;
                    string path=Path.Combine(folder,file);
                    string text=LyricTrack.ReadLrc(path+".lrc");
                    if(String.IsNullOrEmpty(text))continue;
                    var song=LyricTrack.Parse(text,LyricTrack.ReadLrc(path+".zh.lrc"));
                    if(song!=null)return song;
                }
            }catch(Exception){}
            return null;
        }
        async void FetchLyrics(){
            CancelLyrics();
            var item=songClock.Song;
            if(musicSession==null||item==null||!item.Playing||closing)return;
            var current=lookupLyrics=new CancellationTokenSource();
            var token=current.Token;
            string folder=p.LyricFolder;bool online=p.OnlineLyrics;
            long length=songClock.Duration;
            lyricStatus="正在匹配歌词";
            try{
                var track=await Task.Run(()=>ReadLocal(folder,item.Title,item.Artist),token);
                if(lookupLyrics!=current)return;
                if(track!=null){lyricStatus="本地 LRC";lyricTrack=track;}
                if(online&&(track==null||length<=0)){
                    var found=await Task.Run(()=>CloudLyrics.Find(item.Title,item.Artist,length,token),token);
                    if(lookupLyrics!=current)return;
                    if(found!=null)songClock.SetDuration(found.DurationMs);
                    if(track==null){
                        lyricTrack=found==null?null:found.Track;
                        lyricStatus=found==null?"未匹配到歌曲":lyricTrack==null?"暂无同步歌词":"网易云音乐";
                    }
                }else if(track==null)lyricStatus="无同名本地歌词";
            }catch(Exception){
                if(lookupLyrics==current&&lyricTrack==null){
                    lyricStatus="暂时无法获取歌词";retryLyrics=CloudPlayback.Now+45000;
                }
            }finally{
                if(lookupLyrics==current){lookupLyrics=null;RenderLyrics();}
                current.Dispose();
            }
        }
        void RenderLyrics(){
            var item=songClock.Song;
            bool visible=!closing&&p.IslandOn&&p.IslandLyrics&&item!=null&&item.Playing;
            if(!visible){
                if(lyricShown&&lyricWindow!=null){lyricWindow.Hide();lyricWindow.Lyrics.Display("","",false,false);}
                lyricLine=lyricSub="";lyricShown=false;
            }else{
                long position=songClock.Position(CloudPlayback.Now);
                int index=lyricTrack==null||position<0?-1:lyricTrack.IndexAt(position+p.LyricOffset);
                string text=index<0?"":lyricTrack.Line(index);
                string sub=index<0||!p.TranslateLyrics?"":lyricTrack.Translation(index);
                bool title=String.IsNullOrWhiteSpace(text);
                if(title){text=item.Title;sub=item.Artist;}
                if(!test&&lyricWindow==null){
                    lyricWindow=new IslandWindow(true);
                    lyricWindow.Apply(p);
                }
                if(!lyricShown||lyricLine!=text||lyricSub!=sub||lyricTitle!=title){
                    lyricLine=text;lyricSub=sub;lyricTitle=title;
                    if(lyricWindow!=null){
                        if(!lyricShown)lyricWindow.Place(p);
                        lyricWindow.Lyrics.Display(text,sub,title,true);
                    }
                }
                lyricShown=true;
            }
            if(lyricPreview!=null){
                if(lyricShown)lyricPreview.Display(lyricLine,lyricSub,lyricTitle,true);
                else lyricPreview.Display("等待网易云音乐播放","",true,false);
            }
            if(lyricChanged!=null)lyricChanged();
        }
    }
}
