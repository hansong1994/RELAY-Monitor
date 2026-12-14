using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Relay
{
    internal partial class Main
    {
        static readonly TimeSpan ArtInterval=TimeSpan.FromHours(6);
        readonly DispatcherTimer artTimer=new DispatcherTimer(DispatcherPriority.Background);
        bool checkingArt;
        string artError,artResult;
        int artFailures;

        internal static TimeSpan WaitForArtwork(long last,DateTime now){
            if(last<=0 || last>now.Ticks)return TimeSpan.FromSeconds(4);
            var due=ArtInterval-TimeSpan.FromTicks(now.Ticks-last);
            return due>TimeSpan.FromSeconds(4)?due:TimeSpan.FromSeconds(4);
        }
        void StartArtworkChecks(){
            artTimer.Tick+=delegate{artTimer.Stop();if(p.AutoArtwork)CheckArtwork(false);};
            ScheduleArtwork(WaitForArtwork(latestArtwork.Recovered?0:p.ArtworkCheckedUtc,DateTime.UtcNow));
        }
        void ScheduleArtwork(TimeSpan delay){
            artTimer.Stop();
            if(!p.AutoArtwork||test||closing||checkingArt)return;
            artTimer.Interval=delay;artTimer.Start();
        }
        void AutoArtwork(bool enabled){
            p.AutoArtwork=enabled;Changed();
            if(!enabled)artTimer.Stop();
            else if(!checkingArt)CheckArtwork(false);
            RefreshUI();
        }
        static string ArtworkError(Exception ex){
            if(ex is InvalidDataException && ex.Message.Length<68)return ex.Message;
            if(ex is UnauthorizedAccessException)return "无法写入插画缓存";
            if(ex is TimeoutException || ex is OperationCanceledException)return "访问官网超时";
            if(ex is System.Net.WebException || ex is System.Net.Http.HttpRequestException)return "暂时无法连接官网";
            if(ex is NotSupportedException || ex is FileFormatException)return "当前系统无法解码这张插画";
            if(ex.Message.Length<56 && System.Text.RegularExpressions.Regex.IsMatch(ex.Message,@"[\u4e00-\u9fff]"))return ex.Message;
            return "未能取得可用的官网插画";
        }
        void CheckArtwork(bool manual,bool balloon=false){
            if(test||closing||checkingArt||(!manual&&!p.AutoArtwork))return;
            checkingArt=true;artTimer.Stop();galleryMessage="";
            var before=latestArtwork;
            if(IsVisible)RefreshUI();
            ThreadPool.QueueUserWorkItem(delegate{
                Artwork next=null;string error=null;
                try{next=before.Check(manual);}
                catch(Exception e){error=ArtworkError(e).TrimEnd('。',' ');}
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(closing)return;
                    checkingArt=false;
                    bool swapped=next!=null && next!=before;
                    if(next!=null){
                        latestArtwork=next;artError=null;artFailures=0;
                        artResult=next.Hash==before.Hash?"图库已是最新":FollowingArtwork?"插画已更新":"已收录新版，保留所选背景";
                        p.ArtworkCheckedUtc=DateTime.UtcNow.Ticks;
                        if(swapped&&FollowingArtwork)ApplyArtwork(next);
                        Changed();ScheduleArtwork(ArtInterval);
                    }else{
                        artError=error;artFailures++;
                        ScheduleArtwork(TimeSpan.FromMinutes(artFailures==1?15:60));
                    }
                    string message=artError==null?artResult+"  ·  "+latestArtwork.Name:artError+"，已保留当前插画";
                    if(manual)Notify(message);
                    if(balloon && tray!=null)tray.ShowBalloonTip(3500,"RELAY  /  版本插画",message,
                        artError==null?Forms.ToolTipIcon.Info:Forms.ToolTipIcon.Warning);
                    // A previously opened panel can be hidden in the tray during a check.
                    if(swapped&&body.Content!=null&&(page==0||page==4||page==5||page==6||page==10||page==12||page==13))Navigate(page,true);
                    else if(IsVisible||page==6)RefreshUI();
                }));
            });
        }
        string ArtworkStatus(){
            if(checkingArt)return "正在检查官网主视觉…";
            if(artError!=null)return artError+"，已保留当前插画"+(p.AutoArtwork?(artFailures==1?"  ·  15 分钟后重试":"  ·  1 小时后重试"):"");
            if(latestArtwork.Recovered)return "缓存不可用，已回退到可用插画";
            if(p.ArtworkCheckedUtc<=0||p.ArtworkCheckedUtc>DateTime.UtcNow.Ticks)
                return p.AutoArtwork?"首次启动将自动检查官网":"已关闭自动更新，仍可手动更新";
            var last=new DateTime(p.ArtworkCheckedUtc,DateTimeKind.Utc).ToLocalTime();
            return (artResult==null?"":artResult+"  ·  ")+"上次检查 "+last.ToString("MM-dd HH:mm");
        }
    }
}
