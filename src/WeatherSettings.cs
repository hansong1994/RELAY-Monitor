using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay {
    internal partial class Main {
        int weatherReturn=5,weatherSearch;
        readonly DispatcherTimer weatherTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMinutes(20)};
        void BeginWeather(){
            weatherTimer.Tick+=delegate{
                if(!closing&&!Weather.Busy&&p.WeatherMode!=0)UpdateWeather(false);
            };
            if(p.WeatherMode!=0)UpdateWeather(false);
        }
        internal async void UpdateWeather(bool explicitAccess){
            weatherTimer.Stop();
            if(!test&&p.WeatherMode!=0)weatherTimer.Start();
            await Weather.Refresh(p.WeatherMode,p.WeatherCity,p.WeatherLat,p.WeatherLon,explicitAccess);
            if(closing)return;
            DrawIsland();
            if(page==17)RefreshUI();
        }
        void SetWeather(int mode,WeatherPlace place=null){
            if(place!=null){p.WeatherCity=place.Name;p.WeatherLat=place.Latitude;p.WeatherLon=place.Longitude;}
            else{p.WeatherCity="";p.WeatherLat=p.WeatherLon=0;}
            p.WeatherMode=mode;Changed();
            Navigate(17,true);UpdateWeather(mode==1||mode==2);
        }
        internal void OpenWeatherSettings(int parent){weatherReturn=parent;Navigate(17);}
        static void OpenWeatherLink(string route){
            try{Process.Start(new ProcessStartInfo(route){UseShellExecute=true});}
            catch{MessageBox.Show("暂时无法打开链接，请检查系统设置。","RELAY");}
        }
        FrameworkElement WeatherSettings(){
            var wrap=Pad(Stack(),24,0,24,18);
            var update=ActionBtn("\uE72C","刷新天气",()=>UpdateWeather(true),true);
            AutomationProperties.SetName(update,"刷新天气");
            Add(wrap,PageHeading("天气设置","WEATHER",Row(update,Pad(BackButton(weatherReturn),9))));
            var banner=new Grid{Height=142,ClipToBounds=true,Background=Ink};
            var art=Box(artwork.Cover(false,true));art.Margin=new Thickness(-20);
            art.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=14};
            Add(banner,art);
            Add(banner,Box(new LinearGradientBrush(Color.FromArgb(229,15,20,22),Color.FromArgb(124,16,21,26),0)));
            Add(banner,Box(Contours.TaskbarTexture)).Opacity=.46;
            var grid=GridOf("74 * a");Add(banner,Pad(grid,25,0,26));
            var icon=I("\uE753",48,Yellow);Add(grid,icon);
            var copy=Stack();copy.VerticalAlignment=V.Center;
            var city=T("",21,White,true);var text=T("",27,White,true);var status=T("",13,Paper);
            var location=GridOf("27 *");
            Add(location,I("\uE707",18,Yellow));Add(location,city,1);
            Add(copy,location);Add(copy,Pad(text,0,4,0,5));Add(copy,status);Add(grid,copy,1);
            var info=Stack();info.VerticalAlignment=V.Center;
            Add(info,T("桌面工具  /  灵动岛",14,White,true));Add(info,Pad(T("共用天气，每 20 分钟更新",12,Paper),0,8));
            Add(grid,info,2);
            Add(wrap,PanelOf(banner,false,0));
            var current=T("",12,Muted);
            Action refreshWeather=delegate{
                city.Text=String.IsNullOrEmpty(Weather.City)?(p.WeatherMode==3?p.WeatherCity:"本地天气"):Weather.City;
                text.Text=p.WeatherMode==0?"未启用天气":Weather.ShortText;
                city.ToolTip=city.Text;
                status.Text=Weather.Busy?"正在更新…":Weather.Status;
                if(p.WeatherMode!=0&&Weather.Status.StartsWith("Windows 定位",StringComparison.Ordinal)&&!String.IsNullOrEmpty(Weather.City))
                    status.Text+="  ·  附近城市";
                current.Text=p.WeatherMode==3?"已选 "+p.WeatherCity:"输入城市名";
                banner.ToolTip=Weather.Tooltip;
                update.IsEnabled=!Weather.Busy&&p.WeatherMode!=0;
            };
            Watch(refreshWeather);refreshWeather();
            var columns=GridOf("* 14 *");var left=Stack();var right=Stack();
            Add(left,Topline("定位方式","LOCATION"));
            string[] names={"关闭天气","仅 Windows 定位","自动定位 + IP 备用"};
            string[] help={"停止联网并清除当前天气","需要在 Windows 中允许桌面应用访问位置","优先使用 Windows，不可用时按网络出口估算城市"};
            foreach(int k in new[]{2,1,0}){
                int choice=k;
                var row=GridOf("* 26");var lines=Stack();lines.VerticalAlignment=V.Center;
                Add(lines,T(names[choice],14,Ink,true));
                var caption=T(help[choice],12,Muted);caption.ToolTip=help[choice];Add(lines,Pad(caption,0,5));Add(row,lines);
                bool active=p.WeatherMode==choice;
                Add(row,I(active?"\uE73E":"\uE76C",16,active?Ink:Muted),1);
                var pick=Btn(row,()=>SetWeather(choice),active?B("#FFE665"):B("#75FFFFFF"),Ink,64,12);
                pick.HorizontalContentAlignment=H.Stretch;AutomationProperties.SetName(pick,names[choice]);Add(left,Pad(pick,0,0,0,6));
            }
            var privacy=ActionBtn("\uE1D2","Windows 位置权限",()=>OpenWeatherLink("ms-settings:privacy-location"));
            privacy.HorizontalAlignment=H.Left;Add(left,Pad(privacy,0,4,0,8));
            var notice=T("Windows 定位在本机匹配附近城市。天气查询只发送保留一位小数的经纬度。IP 估算由 ipwho.is 提供，使用代理时可能有偏差。",12,Muted);
            notice.TextWrapping=TextWrapping.Wrap;notice.LineHeight=20;Add(left,notice);
            Add(columns,PanelOf(left,false,16));
            Add(right,Topline("手动选城","CITY",current));
            var entry=GridOf("* 8 80");var matches=Stack();
            var query=new TextBox{Height=36,Background=White,Foreground=Ink,BorderThickness=new Thickness(0),FontFamily=Ya,
                FontSize=14,MaxLength=64,Padding=new Thickness(10,0,8,0),VerticalContentAlignment=V.Center};
            AutomationProperties.SetName(query,"天气城市");Add(entry,query);
            var prompt=T("支持中文或英文，例如 杭州、London",13,Muted);prompt.IsHitTestVisible=false;
            Add(entry,Pad(prompt,13,0,8));
            var tips=T("点选搜索结果后将切换到手动城市。",12,Muted);
            int revision=++weatherSearch;
            Action lookup=async delegate{
                string phrase=query.Text.Trim();matches.Children.Clear();
                int request=++revision;
                if(phrase.Length<2){tips.Text="请至少输入两个字。";query.Focus();return;}
                tips.Text="正在查找城市…";
                var places=await Weather.Search(phrase);
                if(closing||page!=17||request!=revision||!wrap.IsLoaded)return;
                tips.Text=places.Count==0?"没有找到城市。试试去掉「市」或「区」，也可检查网络后重试。":"选择城市即可启用手动天气。";
                foreach(var item in places){
                    var place=item;
                    var copyRow=GridOf("a * 17");
                    Add(copyRow,T(place.Name,14,Ink,true));Add(copyRow,Pad(T(place.Description,12,Muted),12,0,5),1);Add(copyRow,I("\uE76C",12,Ink),2);
                    var select=Btn(copyRow,()=>SetWeather(3,place),B("#A0FFFFFF"),Ink,42,10);
                    AutomationProperties.SetName(select,"选用 "+place.Name);
                    select.HorizontalContentAlignment=H.Stretch;select.ToolTip=place.Name+"  "+place.Description;
                    Add(matches,Pad(select,0,4));
                }
            };
            var find=Btn("搜索",lookup,Ink,White,36);AutomationProperties.SetName(find,"搜索城市");Add(entry,find,2);
            query.TextChanged+=delegate{
                revision++;matches.Children.Clear();tips.Text="选择城市后将切换到手动天气。";
                prompt.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            };
            query.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){lookup();e.Handled=true;}};
            Add(right,entry);Add(right,Pad(tips,0,9,0,7));
            Add(right,new ScrollViewer{Content=matches,MaxHeight=208,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            Add(columns,PanelOf(right,false,16),2);Add(wrap,Pad(columns,0,14));
            var sources=Row(T("天气与城市搜索",12,Muted),Pad(Btn("Open-Meteo",()=>OpenWeatherLink("https://open-meteo.com/"),Ghost,Ink,32,9,12),3),
                Btn("CC BY 4.0",()=>OpenWeatherLink("https://creativecommons.org/licenses/by/4.0/"),Ghost,Ink,32,6,12),
                Pad(T("地名数据",12,Muted),16),Btn("GeoNames",()=>OpenWeatherLink("https://www.geonames.org/"),Ghost,Ink,32,7,12));
            Add(wrap,Pad(sources,0,6));return wrap;
        }
    }
}
