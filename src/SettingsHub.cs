using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        sealed class SettingEntry
        {
            internal string Name,Summary,Icon,Terms;
            internal Action Visit;
            internal SettingEntry(string name,string summary,string icon,string aliases,Action visit){
                Name=name;Summary=summary;Icon=icon;Terms=(name+" "+summary+" "+aliases).ToLowerInvariant();Visit=visit;
            }
        }
        Button SettingLink(SettingEntry entry,bool detailed){
            var line=GridOf("a * a");
            var symbol=I(entry.Icon,detailed?20:15,Ink);
            symbol.HorizontalAlignment=H.Center;
            if(detailed){
                var mark=Box(B("#13242729"),symbol,38,38);
                mark.CornerRadius=new CornerRadius(3);Add(line,mark);
                var words=Stack();words.VerticalAlignment=V.Center;
                Add(words,T(entry.Name,15,Ink,true));Add(words,Pad(T(entry.Summary,12,Muted),0,4));
                Add(line,Pad(words,13,0,3),1);
            }else{
                Add(line,symbol);
                var row=GridOf("a *");
                Add(row,T(entry.Name,13,Ink,true));
                var info=T(entry.Summary,12,Muted);info.TextAlignment=TextAlignment.Right;
                line.SizeChanged+=delegate{info.Visibility=line.ActualWidth<183?Visibility.Collapsed:Visibility.Visible;};
                if(entry.Name=="角色头像"&&ShuffleEnabled)portraitChanged=delegate{info.Text="随机 · "+ShownAvatarName;};
                Add(row,Pad(info,6,0,4),1);
                Add(line,Pad(row,10),1);
            }
            Add(line,Pad(I("\uE76C",11,Muted),6),2);
            var b=Btn(line,entry.Visit,Ghost,Ink,detailed?76:43,detailed?15:16);
            b.HorizontalContentAlignment=H.Stretch;
            b.ToolTip=entry.Name+"   ·   "+entry.Summary;
            AutomationProperties.SetName(b,entry.Name);return b;
        }
        // These are in-process previews. Never create a hidden desktop surface,
        // change the actual tool's visibility, or advance its timer here.
        FrameworkElement HomePreview(int index){
            var scene=GridOf("*");scene.Height=146;scene.ClipToBounds=true;
            var painting=artwork.Cover(false,true);
            Rect crop=painting.Viewbox;
            painting.Viewbox=new Rect(crop.X+index*crop.Width/4,crop.Y+crop.Height*.27,crop.Width/4,crop.Height*.46);
            var image=Box(painting);image.Margin=new Thickness(-20);
            image.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=16};
            Add(scene,image);
            var tint=new LinearGradientBrush(Color.FromArgb(156,35,42,46),Color.FromArgb(200,16,22,25),90);
            Add(scene,Box(tint));
            var map=Box(Contours.TaskbarTexture);map.Opacity=.58;
            map.Margin=new Thickness(-index*365,0,0,0);
            Add(scene,map);
            var num=T("0"+(index+1),11,White,true,Mono);
            var tag=Row(Box(Yellow,null,10,3),Pad(num,6));
            tag.HorizontalAlignment=H.Left;tag.VerticalAlignment=V.Top;Add(scene,Pad(tag,12,12));
            FrameworkElement item;
            if(index==0){
                item=WidgetSample(2);
            }else if(index==1){
                var bar=GridOf("28 a * 49");bar.Height=60;bar.Width=392;
                bar.Background=B("#93202528");
                var glyph=GridOf("* 2 *","* 2 *");glyph.Width=17;glyph.Height=17;glyph.HorizontalAlignment=H.Center;
                foreach(int x in new[]{0,2})foreach(int y in new[]{0,2})Add(glyph,Box(White),x,y);
                Add(bar,Pad(glyph,8));
                if(p.LauncherOn)Add(bar,Pad(Box(p.NativeLauncher?Ghost:Yellow,LauncherSample(20),28,28),8),1);
                var data=new Image{Stretch=Stretch.Uniform,VerticalAlignment=V.Center,Height=p.DoubleRow?46:33};
                Watch(()=>data.Source=Taskbar.Preview(BarReadings(),p.DoubleRow,p.Opacity,p.Liquid&&p.LiquidBar&&p.Style==6,
                    p.Refraction,p.Edge,p.Dispersion,p.Highlight,p.CenterPower,p.Relief*p.TaskbarContours/100));
                if(p.Bar.Count>0||BarBatteries().Count>0)Add(bar,Pad(data,8,0,8),2);
                else Add(bar,Pad(T("尚未选择显示指标",14,White),12),2);
                var clockFace=T("",13,White,true,Mono);Watch(()=>clockFace.Text=DateTime.Now.ToString("HH:mm"));
                Add(bar,clockFace,3);
                var frame=Box(Ghost,bar);frame.BorderThickness=new Thickness(1);frame.BorderBrush=B("#91FFFFFF");item=frame;
            }else if(index==2){
                PaintAvatar();
                var face=new IslandFace();face.SetAvatar(ShownAvatarInk);face.Surface.Set(p);
                Watch(delegate{
                    face.Display(CurrentIslandReading(),false);
                });
                item=face;
            }else item=MenuSample();
            var view=new Viewbox{Child=item,Stretch=Stretch.Uniform,VerticalAlignment=V.Center,HorizontalAlignment=H.Center};
            view.MaxWidth=index==0?245:395;
            if(index==0)view.MaxHeight=127;
            Add(scene,index==0?Pad(view,34,9,34,9):Pad(view,16,18,16,18));
            var code=T(index==0?"MINI":index==1?"TASKBAR":index==2?"ISLAND":"TERMINAL",11,B("#ACFFFFFF"),true,Mono);
            code.VerticalAlignment=V.Bottom;code.HorizontalAlignment=H.Right;
            Add(scene,Pad(code,0,0,12,9));
            return scene;
        }
        FrameworkElement ToolCard(int index,string title,string switchLabel,bool on,Action<bool> change,Action open,SettingEntry[] rows){
            var stack=Stack();
            var head=GridOf("* a");head.Height=55;
            var titleRow=Row(T(title,16,Ink,true),Pad(I("\uE76C",12,Ink),10));
            var main=Btn(titleRow,open,Ghost,Ink,47,0);
            main.HorizontalContentAlignment=H.Left;AutomationProperties.SetName(main,title);
            Add(head,main);
            var toggle=Switch("显示"+switchLabel,on,change);
            toggle.ToolTip=index==1?"仅显示或隐藏性能数据条，任务栏材质单独设置。":"显示或隐藏"+switchLabel;
            var state=T(index==1?(on?"数据条开":"数据条关"):on?"已开启":"已关闭",12,Muted);
            Add(head,Row(state,Pad(toggle,8)),1);
            var preview=Btn(HomePreview(index),open,Ghost,Ink,146,0);
            preview.HorizontalContentAlignment=H.Stretch;preview.ToolTip="打开"+title+"设置";
            AutomationProperties.SetName(preview,title+"预览");
            Add(stack,preview);Add(stack,Pad(head,11,0,10));
            foreach(var row in rows){
                Add(stack,Pad(Line(),15,0,15));
                var b=SettingLink(row,false);
                AutomationProperties.SetName(b,title+" · "+row.Name);
                Add(stack,b);
            }
            return PanelOf(stack,false,0);
        }
        FrameworkElement Settings(){
            var wrap=Pad(Stack(),24,0,24,4);
            var home=Stack();var results=Stack();
            var query=settingsQuery=new TextBox{Height=34,VerticalContentAlignment=V.Center,
                Margin=new Thickness(36,0,32,0),Background=Ghost,BorderThickness=new Thickness(0),
                Foreground=Ink,FontSize=13,FontFamily=Ya};
            AutomationProperties.SetName(query,"搜索设置");
            var box=GridOf("*");box.Width=305;box.Height=35;box.Background=Ice;
            var ico=I("\uE721",14,Muted);ico.HorizontalAlignment=H.Left;
            var hint=T("搜索设置，如温度、头像、透明度",13,Muted);hint.IsHitTestVisible=false;
            var clear=Btn(I("\uE711",12,Ink),()=>{query.Clear();query.Focus();},Ghost,Ink,30,10);clear.HorizontalAlignment=H.Right;
            AutomationProperties.SetName(clear,"清除设置搜索");
            Add(box,Pad(ico,13));Add(box,Pad(hint,37));Add(box,query);Add(box,clear);
            var branding=ActionBtn("\uE771","图标与底色",OpenBranding);
            AutomationProperties.SetName(branding,"图标与底色");
            var gear=ActionBtn("\uE83F","外设电量",()=>OpenPeripherals(5),true);
            AutomationProperties.SetName(gear,"外设电量");
            var heading=PageHeading("设置中心","SETTINGS",Row(gear,Pad(branding,8),Pad(box,10)));Add(wrap,heading);
            Add(wrap,home);Add(wrap,results);

            var tools=GridOf("* 12 * 12 * 12 *");Add(home,tools);
            PaintAvatar();
            string metrics="CPU CPU温度 处理器 GPU GPU温度 显卡 内存 RAM 网络 磁盘 网速 硬盘 频率 占用率 显示数据";
            string effects="透明度 毛玻璃 液态玻璃 模糊 磨砂 等高线";
            var miniSettings=new[]{
                new SettingEntry("显示指标",p.MiniItems.Count+" 项","\uE9E9",metrics,()=>OpenMetrics(12)),
                new SettingEntry("外观与位置",p.MiniCompact?"横向数据条":"纵向曲线","\uE790",effects+" 分辨率 缩放 多屏 副屏 记忆位置 自动避让 重置位置 重置mini位置 重置天气卡片位置 重置便笺位置 重置便签位置 独立拖动 单独移动 时钟 日期 背景开关 开关 显示 隐藏 窗口布局 横向数据条 纵向曲线 双行 任务栏同款 置顶",()=>GoToSection(12,"widget")),
                new SettingEntry("背景插画","图库 · 构图","\uE91B","图片 调整 裁剪 缩放 本地 版本",OpenGallery)
            };
            var barSettings=new[]{
                new SettingEntry("显示指标",p.Bar.Count+" 项","\uE9E9",metrics,()=>OpenMetrics(4)),
                new SettingEntry("数据条布局",p.DoubleRow?"双行":"单行","\uE8FD","排序 顺序 对齐 偏移 全屏 自动隐藏 单行 双行 透明度 位置 开关",()=>GoToSection(4,"strip")),
                new SettingEntry("任务栏外观","材质 · 色调","\uE790",effects+" 样式 美化 系统原样",()=>GoToSection(4,"taskbar"))
            };
            int count=AvailableIslandSlots().Length;
            var islandSettings=new[]{
                new SettingEntry("轮播内容",count==1?"固定显示":count+" 项 · "+p.IslandSeconds+" 秒","\uE8FD",metrics+" 时间 轮播时间 轮播间隔 轮播速度 间隔 每项停留 电池 电量 速度 滚动 顺序 切换",()=>GoToSection(10,"playlist")),
                new SettingEntry("外观与位置","顶部 · "+p.IslandScale+"%","\uE790",effects+" 缩放 大小 顶部 间距 全屏 隐藏 开关",()=>GoToSection(10,"island")),
                new SettingEntry("角色头像",ShuffleEnabled?"随机 · "+ShownAvatarName:avatarName,"\uE77B","干员 灵动岛头像 更换 自定义 本地 上传 缩放 取景 更新 随机头像 启动随机 随机轮播 每次启动软件时随机 每次轮播时随机",()=>OpenPortraits(5))
            };
            var menuSettings=new[]{
                new SettingEntry("按钮位置",LauncherModeName(),"\uE7F4","任务栏 开始按钮 按钮显示 位置 偏移 开关 拖动 自由定位 系统图标 固定 黄色悬浮按钮",()=>GoToSection(16,"launcher")),
                new SettingEntry("菜单外观",p.TerminalScale+"% · 透明 "+p.TerminalTransparency+"%","\uE77B","菜单大小 比例 屏幕占比 缩放 账户 用户头像 背景透明度 菜单透明度 磨砂程度 模糊 毛玻璃 毛玻璃磨砂程度",()=>GoToSection(16,"size")),
                new SettingEntry("常用应用",p.TerminalPieces+" 枚棋子","\uECAA","地形图 频次 排行 快捷方式 固定应用",()=>GoToSection(16,"pieces"))
            };
            var groups=new[]{miniSettings,barSettings,islandSettings,menuSettings};
            var names=new[]{"桌面工具","任务栏","灵动岛","开始菜单"};
            Add(tools,ToolCard(0,names[0],"桌面工具",p.MiniOn,ShowMini,()=>Navigate(12),miniSettings));
            Add(tools,ToolCard(1,names[1],"任务栏数据条",p.BarOn,SetStrip,()=>Navigate(4),barSettings),2);
            Add(tools,ToolCard(2,names[2],"灵动岛",p.IslandOn,SetIslandVisible,()=>Navigate(10),islandSettings),4);
            Add(tools,ToolCard(3,names[3],"开始菜单按钮",p.LauncherOn,SetLauncherVisible,()=>Navigate(16),menuSettings),6);
            var shared=new[]{
                new SettingEntry("总览指标","监测卡片、进程排行","\uE80F",metrics+" 显示定制 面板",()=>OpenMetrics(0)),
                new SettingEntry("主面板外观","面板材质、置顶、插画","\uE771",effects+" 详细面板 底色浓度",()=>Navigate(13)),
                new SettingEntry("插画图库","版本插画、本地图片、构图","\uE91B","背景 壁纸 缩放 调整位置 自动更新 导入图片 历史 上传",OpenGallery),
                new SettingEntry("液态玻璃","实时折射、等高线密度","\uE790","光学 画面 采样率 帧率 色散 高光 边缘 流动 纹理",()=>OpenOptics(5)),
                new SettingEntry("测温与显卡","CPU 测温、显卡识别","\uE9D9","温度 CPU温度 GPU温度 NA 核显 独显 显卡温度 驱动 传感器 组件 LibreHardwareMonitor",()=>Navigate(8)),
                new SettingEntry("常规与提醒","采样、启动、高负载提醒","\uE713","刷新间隔 频率 开机 自启 托盘 关闭 后台 退出 配置目录 报警 阈值 CPU内存 GPU温度 版本",()=>Navigate(15))
            };
            var subtitle=Pad(Topline("主面板与通用设置","PREFERENCES"),0,9);Add(home,subtitle);
            var common=GridOf("* 14 * 14 *","a 9 a");
            for(int i=0;i<shared.Length;i++)Add(common,PanelOf(SettingLink(shared[i],true),false,0),i%3*2,i/3*2);
            Add(home,common);
            var footer=GridOf("* a");footer.Height=49;
            var weatherLink=ActionBtn("\uE753","天气设置",()=>OpenWeatherSettings(5));
            AutomationProperties.SetName(weatherLink,"天气设置");
            Add(footer,Row(weatherLink,Pad(T("各项修改自动保存。任务栏开关只控制性能数据条。",12,Muted),12)));
            Add(footer,Btn("退出 RELAY",Exit,Ghost,Muted,31,0,12),1);Add(home,footer);

            // Keep all six shared destinations on screen on small laptop displays.
            Action resize=delegate{
                bool compact=root.ActualHeight<779;
                heading.Height=compact?59:74;
                subtitle.Margin=new Thickness(0,compact?1:9,0,0);
                footer.Height=compact?34:49;
                foreach(Border panel in common.Children)((Button)panel.Child).Height=compact?61:76;
                foreach(Border panel in tools.Children){
                    var card=(StackPanel)panel.Child;
                    var preview=(Button)card.Children[0];
                    preview.Height=((Grid)preview.Content).Height=compact?96:146;
                    ((Grid)card.Children[1]).Height=compact?46:55;
                    foreach(var row in card.Children.OfType<Button>().Skip(1))row.Height=compact?37:43;
                }
            };
            SizeChangedEventHandler resizing=delegate{resize();};
            wrap.Loaded+=delegate{root.SizeChanged+=resizing;resize();};
            wrap.Unloaded+=delegate{root.SizeChanged-=resizing;};
            resize();
            string[][] descriptions={
                new[]{"选择桌面小窗中的指标","调整布局、玻璃和置顶，分别重置 MINI、天气卡片与便笺的位置","更换桌面工具和总览的背景，调整构图"},
                new[]{"选择任务栏数据条中的指标","单行或双行、排序、位置、数据条透明度与全屏隐藏","整条任务栏的样式、透明度、模糊和等高线"},
                new[]{"选择项目、排序与每项停留时间","顶部间距、大小、底色浓度、磨砂与全屏隐藏","选择干员、导入本地头像、调整取景与自动更新"},
                new[]{"系统图标排序与悬浮按钮位置","菜单占比、背景透明度、磨砂程度和 Windows 账户头像","地图上的应用数量和十个快捷入口"}
            };
            var index=new List<SettingEntry>();
            for(int i=0;i<groups.Length;i++){
                foreach(var row in groups[i]){
                    string aliases=i==0?"mini 小工具 迷你窗 悬浮窗 桌面小工具":i==1?"taskbar 任务栏工具":i==2?"island 灵动岛":"个人终端 开始菜单 launcher start menu";
                    index.Add(new SettingEntry(names[i]+"   /   "+row.Name,descriptions[i][Array.IndexOf(groups[i],row)],row.Icon,aliases+" "+row.Terms,row.Visit));
                }
            }
            index.Add(new SettingEntry("任务栏   /   同步到副屏","多显示器共用性能数据、等高线和玻璃设置","\uE7F4","双屏 多屏 副屏 副显示器 第二屏 扩展屏 主屏 多显示器 任务栏 同步",()=>GoToSection(4,"screens")));
            index.Add(new SettingEntry("开始菜单   /   终端样式","环形终端、经典终端和菜单动效","\uE7F4","个人终端 主菜单 样式切换 菜单样式 旧版 新版 布局 圆盘 动画 开合 视差 鼠标跟随",()=>GoToSection(16,"style")));
            index.Add(new SettingEntry("图标与底色","应用图标、图标底色、主界面底色与 Logo 配色","\uE771","桌面工具 自定义图标 应用程序图标 托盘 快捷方式 本地图片 ico 颜色 背景色 主题 色相 HSB 透明背景 标志 饱和度 亮度 Logo颜色",OpenBranding));
            index.Add(new SettingEntry("灵动岛   /   网易云音乐","同步歌词、翻译与进度校准","\uE8D6","网易云音乐 同步歌词 播放 音乐 进度 原文 译文 歌词翻译 LRC",()=>Navigate(18)));
            index.Add(new SettingEntry("外设电量","按设备选择桌面小窗、任务栏与灵动岛的电量显示","\uE83F","蓝牙 耳机 鼠标 键盘 数位板 充电 ROG Wacom 电池 电量 桌面工具 任务栏 灵动岛",()=>OpenPeripherals(5)));
            index.Add(new SettingEntry("天气设置","自动定位、手动选城、桌面工具和灵动岛共用","\uE753","天气 城市 定位 日期 时间 气温 桌面工具 灵动岛 weather",()=>OpenWeatherSettings(5)));
            index.Add(new SettingEntry("桌面工具   /   日常工具","可分别拖动的天气卡片和便笺","\uE70B","便笺 便签 记事 新增 删除 切换条目 时钟 日历 时间 日期 天气卡片 拖动 移动",()=>Navigate(12)));
            index.AddRange(shared);
            Action filter=delegate{
                string phrase=query.Text.Trim().ToLowerInvariant();
                foreach(string term in new[]{"桌面小工具","桌面工具","任务栏","灵动岛","开始菜单","总览","mini","主面板"}){
                    if(phrase.StartsWith(term)&&phrase.Length>term.Length){phrase=term+" "+phrase.Substring(term.Length);break;}
                }
                var words=phrase.Split(new[]{' ','　','\t'},StringSplitOptions.RemoveEmptyEntries);
                bool active=words.Length>0;
                clear.Visibility=results.Visibility=active?Visibility.Visible:Visibility.Collapsed;
                home.Visibility=hint.Visibility=active?Visibility.Collapsed:Visibility.Visible;
                results.Children.Clear();
                if(!active)return;
                var list=index.Where(e=>words.All(word=>e.Terms.Contains(word)||e.Terms.Replace(" ","").Contains(word)))
                    .OrderByDescending(e=>words.All(word=>e.Name.ToLowerInvariant().Contains(word)))
                    .ThenByDescending(e=>e.Name=="测温与显卡"&&words.Any(w=>w.Contains("温度")))
                    .ThenByDescending(e=>phrase.Contains("任务栏")&&phrase.Contains("透明度")&&e.Name.EndsWith("任务栏外观"))
                    .ThenByDescending(e=>words.All(word=>e.Summary.ToLowerInvariant().Contains(word))).ToList();
                Add(results,Topline("搜索结果","SEARCH",T(list.Count+" 项",13,Muted)));
                if(list.Count==0)Add(results,Pad(T("没有找到相关设置。试试「轮播」「测温」或「刷新」。",14,Muted),0,20));
                foreach(var found in list)Add(results,Pad(PanelOf(SettingLink(found,true),false,0),0,0,0,7));
                body.ScrollToHome();
            };
            query.TextChanged+=delegate{filter();};
            query.KeyDown+=(sender,e)=>{
                if(e.Key!=Key.Enter)return;
                var first=results.Children.OfType<Border>().FirstOrDefault();
                if(first!=null){((Button)first.Child).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}
            };
            filter();return wrap;
        }
    }
}
