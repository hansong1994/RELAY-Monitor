using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using State=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Relay {
    // Only the desktop player's media session is eligible. Don't fall back
    // to the default session: it may contain browser/video meeting titles.
    internal sealed class CloudPlayback {
        internal sealed class Sample {
            internal string Title="", Artist="";
            internal bool Playing;
            internal long At,Duration,Position=-1;
            internal double Ratio=-1,Rate=1;
            internal bool Same(Sample other){
                return other!=null&&other.Title==Title&&other.Artist==Artist;
            }
        }
        static readonly Stopwatch Watch=Stopwatch.StartNew();
        internal static long Now {get{return Watch.ElapsedMilliseconds;}}
        Manager manager;
        long nextBar;
        string previousTitle;
        internal static bool Matches(string id){
            if(String.IsNullOrWhiteSpace(id))return false;
            string leaf=id.Substring(Math.Max(id.LastIndexOf('\\'),id.LastIndexOf('/'))+1);
            return leaf.Equals("cloudmusic.exe",StringComparison.OrdinalIgnoreCase)||
                leaf.Equals("cloudmusic",StringComparison.OrdinalIgnoreCase)||
                id.StartsWith("NetEase.CloudMusic_",StringComparison.OrdinalIgnoreCase);
        }
        static async Task<T> Wait<T>(Windows.Foundation.IAsyncOperation<T> op,CancellationToken token){
            var ready=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(token)){
                stop.CancelAfter(3200);
                using(stop.Token.Register(delegate{
                    ready.TrySetCanceled();
                    try{((Windows.Foundation.IAsyncInfo)op).Cancel();}catch{}
                })){
                    op.Completed=delegate(Windows.Foundation.IAsyncOperation<T> r,Windows.Foundation.AsyncStatus s){
                        try{ready.TrySetResult(r.GetResults());}catch(Exception e){ready.TrySetException(e);}
                    };
                    return await ready.Task.ConfigureAwait(false);
                }
            }
        }
        internal async Task<Sample> Read(bool bar,CancellationToken token){
            try{
                token.ThrowIfCancellationRequested();
                if(manager==null)manager=await Wait(Manager.RequestAsync(),token).ConfigureAwait(false);
                Session active=null;
                foreach(var candidate in manager.GetSessions()){
                    if(!Matches(candidate.SourceAppUserModelId))continue;
                    var status=candidate.GetPlaybackInfo().PlaybackStatus;
                    if(status==State.Playing){active=candidate;break;}
                    if(status==State.Paused)active=candidate;
                }
                if(active==null){previousTitle=null;return null;}
                var properties=await Wait(active.TryGetMediaPropertiesAsync(),token).ConfigureAwait(false);
                var play=active.GetPlaybackInfo();
                if(properties==null||string.IsNullOrWhiteSpace(properties.Title))return null;
                var sample=new Sample{Title=properties.Title.Trim(),Artist=(properties.Artist??"").Trim(),
                    Playing=play.PlaybackStatus==State.Playing,At=Now};
                double rate=play.PlaybackRate??1;
                if(rate>=.25&&rate<=4)sample.Rate=rate;
                try{
                    var line=active.GetTimelineProperties();
                    long len=(long)(line.EndTime-line.StartTime).TotalMilliseconds;
                    long pos=(long)(line.Position-line.StartTime).TotalMilliseconds;
                    double age=(DateTimeOffset.UtcNow-line.LastUpdatedTime).TotalMilliseconds;
                    if(len>0&&len<86400000)sample.Duration=len;
                    if(pos>=0&&age>=-2000&&age<86400000&&(pos>0||age<1800&&len>0)){
                        long timed=pos+(sample.Playing?(long)(Math.Max(0,age)*sample.Rate):0);
                        if(len<=0||timed<=len+1200)sample.Position=timed;
                    }
                }catch{}
                if(sample.Position<0&&bar&&sample.Playing&&(Now>=nextBar||previousTitle!=sample.Title)){
                    token.ThrowIfCancellationRequested();
                    try{sample.Ratio=CloudProgress.Read();}catch{sample.Ratio=-1;}
                    nextBar=Now+1500;
                }
                previousTitle=sample.Title;
                return sample;
            }catch{manager=null;throw;}
        }
    }

    internal sealed class SongClock {
        internal CloudPlayback.Sample Song;
        internal long Duration;
        internal string Source="";
        internal bool Known {get{return anchor>=0;}}
        double anchor=-1,rate=1;
        long origin;
        double fraction=-1;
        long fractionAt;
        bool sawIdle;
        internal bool Manual { get; private set; }
        internal void Align(long ms,long now){
            Manual=true;fraction=-1;Set(ms,now,"手动校准");
        }
        internal void Automatic(){
            Manual=false;fraction=-1;Source=Known?"等待自动校准":"";
        }
        internal long Position(long now){
            if(!Known)return -1;
            return (long)(anchor+(Song!=null&&Song.Playing?Math.Max(0,now-origin)*rate:0));
        }
        internal void Set(long ms,long now,string source){
            anchor=Math.Max(0,ms);origin=now;Source=source;
        }
        internal void SetDuration(long duration){
            if(duration<=0||Duration>0)return;
            Duration=duration;
            if(!Manual&&fraction>=0&&Song!=null&&Song.Playing){
                Set((long)(fraction*Duration),fractionAt,"进度条校准");
            }
        }
        internal bool Accept(CloudPlayback.Sample next,bool interrupted=false){
            if(next==null){
                bool changed=Song!=null;Song=null;Duration=0;anchor=-1;fraction=-1;sawIdle=!interrupted;Manual=false;Source="";
                return changed;
            }
            bool fresh=!next.Same(Song);
            if(fresh){
                anchor=-1;Duration=0;fraction=-1;Source="";Manual=false;
                // Joining an already playing session is not the beginning of
                // a song. Only infer a start when we observed the transition.
                if(Song!=null||sawIdle)Set(0,next.At,"跟随切歌");
            }else if(Known){
                anchor=Position(next.At);origin=next.At;
            }
            rate=next.Rate;Song=next;
            if(next.Duration>0)Duration=next.Duration;
            // Some players repeat without publishing a title change. When no
            // position is available let the known duration roll the clock over.
            if(next.Playing&&Duration>0&&anchor>=Duration+750&&
                    (Manual||next.Position<0&&next.Ratio<0)){
                anchor%=Duration;fraction=-1;
                if(!Manual)Source="按时长循环";
            }
            if(Manual)return fresh;
            if(next.Position>=0){
                Set(next.Position,next.At,"系统时间轴");fraction=-1;
            }else if(next.Ratio>=0&&next.Ratio<=1&&next.Ratio!=fraction){
                fraction=next.Ratio;fractionAt=next.At;
                if(Duration>0){
                    var ms=(long)(fraction*Duration);
                    if(!Known||Math.Abs(anchor-ms)>340||Source!="进度条校准")Set(ms,next.At,"进度条校准");
                }
            }
            return fresh;
        }
    }
}
