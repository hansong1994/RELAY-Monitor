using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;
namespace Relay {
    internal partial class Main {
        void SetLauncherVisible(bool value){
            p.LauncherOn=value;Changed();ConfigureBar();
            if(value){WarmAtlas();LoadCatalog();LoadAccount();}
            if(page==5)Navigate(5,true);
        }
        static readonly string[] PlacementNames={"徽标右侧","靠左","靠右","自由定位"};
        string LauncherModeName(){return p.NativeLauncher?"系统图标":PlacementNames[p.LauncherPosition];}
        void LauncherMoved(int fraction){
            if(!p.LauncherOn||p.NativeLauncher&&!nativeUnavailable)return;
            p.LauncherPosition=3;p.LauncherInset=fraction;Changed();
            if(IsVisible&&(page==16||page==5))Navigate(page,true);
        }
        UIElement LauncherSample(int size){
            if(p.NativeLauncher)return new Image{Width=size,Height=size,Source=IconBitmap(size*2),Stretch=Stretch.Uniform};
            return EndfieldLogo(size,Ink);
        }
        void LauncherControls(StackPanel left){
            Add(left,Topline("按钮位置","LAUNCHER"));
            var modes=GridOf("* 6 *");
            for(int i=0;i<2;i++){
                bool native=i==0,selected=p.NativeLauncher==native;
                var name=native?"系统图标":"黄色悬浮按钮";
                var ink=selected?White:Ink;
                var icon=native?(UIElement)new Image{Source=IconBitmap(40),Width=20,Height=20}:Box(Yellow,EndfieldLogo(15,Ink),20,20);
                var button=Btn(Row(icon,Pad(T(name,13,ink,true),8)),delegate{
                    if(p.NativeLauncher==native&&!nativeUnavailable)return;
                    p.NativeLauncher=native;nativeUnavailable=false;
                    Changed();ConfigureBar();Navigate(16,true);
                },selected?Ink:White,ink,38,5);
                AutomationProperties.SetName(button,name);
                Add(modes,button,i*2);
            }
            Add(left,modes);
            if(p.NativeLauncher){
                var line=GridOf("26 *");
                Add(line,I("\uE7F4",16,Ink));
                var hint=T("在任务栏上直接拖动 RELAY，可排到其他应用之间。",13,Ink,true);
                hint.TextWrapping=TextWrapping.Wrap;hint.LineHeight=21;
                Add(line,hint,1);Add(left,Pad(line,0,13));
                var help=T("右键图标选择「固定到任务栏」，下次启动也能保留顺序。开始和搜索是系统保留位置。",12,Muted);
                help.TextWrapping=TextWrapping.Wrap;help.LineHeight=20;
                Add(left,Pad(help,0,6));
                if(nativeUnavailable)Add(left,Pad(T("系统图标不可用，正在使用悬浮按钮。点击系统图标重试。",12,AlarmRed),0,6));
                return;
            }
            var options=GridOf("* * * *");
            for(int j=0;j<PlacementNames.Length;j++){
                int k=j;
                var key=Btn(PlacementNames[j],delegate{
                    int actual=bar==null?-1:bar.LauncherFraction;
                    if(k==3&&p.LauncherPosition==3)return;
                    p.LauncherPosition=k;p.LauncherInset=k==3?(actual<0?5000:actual):0;
                    Changed();ConfigureBar();Navigate(16,true);
                },p.LauncherPosition==j?Yellow:White,Ink,29,3,12);
                AutomationProperties.SetName(key,PlacementNames[j]);Add(options,Pad(key,0,0,j==3?0:3),j);
            }
            Add(left,Pad(options,0,9));
            if(p.LauncherPosition==3){
                var position=new Slider{Minimum=0,Maximum=10000,Value=p.LauncherInset,SmallChange=10,LargeChange=250,
                    TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=V.Center};
                AutomationProperties.SetName(position,"横向位置");
                var value=T("",14,Ink,true,Din);value.TextAlignment=TextAlignment.Right;
                var line=GridOf("78 * 68");line.Height=42;Add(line,T("横向位置",14,Ink,true));Add(line,position,1);Add(line,value,2);
                Action update=delegate{value.Text=(position.Value/100).ToString("0.##")+" %";};
                position.ValueChanged+=delegate{p.LauncherInset=(int)Math.Round(position.Value);update();Changed();ConfigureBar();};
                update();Add(left,line);
            }else Add(left,SettingRow("向内偏移",Slide(p.LauncherInset,0,600,2," DIP",v=>{p.LauncherInset=v;ConfigureBar();},162),null,42));
            var status=T("",12,Muted);Action refreshPlacement=delegate{
                status.Text=bar==null?"自动避开搜索、已固定应用和系统托盘。":bar.LauncherStatus;
                if(bar!=null&&bar.LauncherFraction>=0)status.Text+="  ·  实际位置 "+(bar.LauncherFraction/100d).ToString("0.#")+"%";
                status.ToolTip=status.Text;
            };
            Watch(refreshPlacement);refreshPlacement();Add(left,status);
        }
        static U SampleAt<U>(Canvas parent,U item,double x,double y) where U:FrameworkElement{
            Canvas.SetLeft(item,x);Canvas.SetTop(item,y);return Add(parent,item);
        }
        void SampleRelief(Canvas background,double x,double y,double diameter){
            var relief=SampleAt(background,Box(Contours.TaskbarTexture,null,diameter,diameter),x,y);
            relief.CornerRadius=new CornerRadius(diameter/2);
            bool ready=false;
            Action update=delegate{
                if(ready||atlas==null)return;
                relief.Background=new ImageBrush(atlas);ready=true;
            };
            update();if(!ready)Watch(update);
        }
        static void SampleCard(Canvas scene,string glyph,double x,double y,double skew,bool large){
            double width=large?39:21,height=large?23:19;
            var shadow=SampleAt(scene,Box(B("#B2181C1D"),null,height,width),x-2,y+2);
            shadow.BorderBrush=B("#85FFFFFF");shadow.BorderThickness=new Thickness(.7);
            var symbol=I(glyph,large?14:11,Ink);symbol.HorizontalAlignment=H.Center;
            var face=SampleAt(scene,Box(Paper,symbol,height,width),x,y);
            face.CornerRadius=shadow.CornerRadius=new CornerRadius(2);
            face.RenderTransform=shadow.RenderTransform=new SkewTransform(skew,0);
            symbol.RenderTransform=new SkewTransform(-skew,0);
            face.RenderTransformOrigin=shadow.RenderTransformOrigin=symbol.RenderTransformOrigin=new Point(.5,.5);
        }
        // Use the real pin coordinates at 30% scale. No application scan or
        // user details are needed to show the two layouts in Settings.
        void OrbitSample(Canvas scene,Canvas background){
            scene.UseLayoutRounding=false;
            TextOptions.SetTextFormattingMode(scene,TextFormattingMode.Ideal);
            var dial=SampleAt(background,Box(B("#D5111619"),null,168,168),76,4);
            dial.CornerRadius=new CornerRadius(84);
            SampleRelief(background,89,17,142);
            SampleAt(background,new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M94,137 A82,82 0 0 1 78,91 M78,84 A82,82 0 0 1 118,18 M202,18 A82,82 0 0 1 240,69 M241,76 A82,82 0 0 1 226,137"),
                Stroke=Paper,StrokeThickness=2
            },0,0);
            var ring=SampleAt(background,Box(Ghost,null,150,150),85,13);
            ring.CornerRadius=new CornerRadius(75);ring.BorderThickness=new Thickness(.6);ring.BorderBrush=B("#AAC6AA5A");
            SampleAt(scene,EndfieldLogo(12,Yellow),9,8);
            string[] icons={"\uECAA","\uE8B7","\uE9D9","\uE713"};
            for(int i=0;i<4;i++)
                SampleCard(scene,icons[i],new[]{32,21,15,21}[i],29+i*27,new[]{-24,-12,0,14}[i],true);
            string[] apps={"\uE770","\uE896","\uE8A5","\uEB9F","\uE74D","\uE8EF","\uE70B","\uE9D9","\uE767","\uE701"};
            for(int i=0;i<apps.Length;i++){
                int n=i/2;
                SampleCard(scene,apps[i],new[]{246,253,256,252,243}[n]+25*(i%2),37+23*n,
                    new[]{15,8,0,-8,-15}[n],false);
            }
            var slide=SampleAt(scene,Box(artwork.Cover(true),null,24,66),222,6);
            slide.BorderBrush=Yellow;slide.BorderThickness=new Thickness(1,1,0,0);
            slide.RenderTransform=new SkewTransform(10,0);
            for(int i=0;i<3;i++)SampleAt(scene,Box(i==0?Yellow:Grey,null,1.5,17),234+19*i,32);
            var account=SampleAt(scene,Box(Dark,Row(Pad(I("\uE77B",12,Paper),7),Pad(T("RELAY",9,White,true,Din),7)),20,62),31,145);
            account.BorderThickness=new Thickness(0,0,1,1);account.BorderBrush=Yellow;
            var power=I("\uE7E8",10,White);power.HorizontalAlignment=H.Center;
            SampleAt(scene,Box(AlarmRed,power,14,14),11,147);
            SampleAt(scene,new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M103,136 H158 V155 Q127,155 103,136 Z M162,136 H217 Q193,155 162,155 Z"),
                Fill=Yellow,Stroke=Ink,StrokeThickness=1
            },0,0);
            SampleAt(scene,I("\uE8B7",10,Ink),135,139);SampleAt(scene,I("\uE9D9",10,Ink),175,139);
            var pieces=Add(scene,new Canvas());
            int count=0;
            Action draw=delegate{
                if(count==p.TerminalPieces)return;
                count=p.TerminalPieces;pieces.Children.Clear();
                var tips=Terminal.OrbitSites(count);
                for(int i=0;i<tips.Length;i++){
                    var pos=tips[i];double x=pos.X*.3,y=pos.Y*.3;
                    SampleAt(pieces,Box(Yellow,null,6,2),x-1,y-6);
                    var glyph=I(apps[i],9,Ink);glyph.HorizontalAlignment=H.Center;
                    var tag=SampleAt(pieces,Box(i==0?Yellow:White,glyph,15,15),x-7.5,y-19);
                    tag.CornerRadius=new CornerRadius(3);tag.BorderThickness=new Thickness(1.5);tag.BorderBrush=Ink;
                }
            };
            draw();Watch(draw);
        }
        // A lightweight preview keeps the settings page independent of a live popup.
        FrameworkElement MenuSample(Canvas background=null){
            WarmAtlas();
            var sample=new Canvas{Width=p.TerminalOrbit?312:376,Height=p.TerminalOrbit?180:170,ClipToBounds=true};
            if(background==null)background=new Canvas();
            background.Width=sample.Width;background.Height=sample.Height;
            background.Opacity=Terminal.BackdropOpacity(p);
            background.Background=B("#CA10161B");
            Add(sample,background);
            Add(background,new Contours{Width=sample.Width,Height=sample.Height,Opacity=.4});
            if(p.TerminalOrbit){OrbitSample(sample,background);return sample;}
            var ring=new Border{Width=170,Height=170,CornerRadius=new CornerRadius(85),BorderBrush=B("#B4FFFFFF"),BorderThickness=new Thickness(1.5),Background=B("#AC111619")};
            Canvas.SetLeft(ring,103);background.Children.Add(ring);
            SampleRelief(background,108,5,160);
            string[] signs={"\uECAA","\uE8B7","\uE9D9","\uE713"};
            for(int i=0;i<4;i++){
                var b=Box(i==0?Yellow:Paper,I(signs[i],16,Ink),32,58);
                ((TextBlock)b.Child).HorizontalAlignment=H.Center;b.CornerRadius=new CornerRadius(2);
                Canvas.SetLeft(b,i==1||i==2?26:41);Canvas.SetTop(b,12+i*38);Add(sample,b);
                for(int j=0;j<2;j++){
                    var r=Box(Paper,I(signs[(i+j+1)%4],12,Ink),32,34);
                    ((TextBlock)r.Child).HorizontalAlignment=H.Center;r.CornerRadius=new CornerRadius(2);
                    Canvas.SetLeft(r,(i==1||i==2?281:266)+j*39);Canvas.SetTop(r,12+i*38);Add(sample,r);
                }
            }
            var dots=new Canvas{Width=376,Height=170};Add(sample,dots);
            int oldCount=0;
            Action draw=delegate{
                if(oldCount==p.TerminalPieces)return;
                oldCount=p.TerminalPieces;dots.Children.Clear();
                foreach(var pos in Terminal.Sites(oldCount)){
                    var marker=Box(Dark,Box(Yellow,null,5,5),11,11);
                    marker.BorderThickness=new Thickness(1);marker.BorderBrush=White;marker.CornerRadius=new CornerRadius(3);
                    Canvas.SetLeft(marker,182+(pos.X-520)*.31);Canvas.SetTop(marker,71+(pos.Y-286)*.31);Add(dots,marker);
                }
            };
            draw();Watch(draw);return sample;
        }
        FrameworkElement TerminalSettings(){
            var wrap=Pad(Stack(),24,0,24,14);
            var open=ActionBtn("\uE8A7","打开开始菜单",OpenTerminal,true);
            AutomationProperties.SetName(open,"打开开始菜单");
            Add(wrap,PageHeading("开始菜单","PERSONAL TERMINAL",Row(open,Pad(BackButton(),8))));
            var scene=GridOf("a * a");scene.Height=156;scene.ClipToBounds=true;
            var backdrop=Box(artwork.Cover(false,true));backdrop.Margin=new Thickness(-48);
            var frost=new System.Windows.Media.Effects.BlurEffect{Radius=p.TerminalBlur*.45,RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance};
            backdrop.Effect=frost;
            var hero=new Grid{ClipToBounds=true,Background=Ink};
            Add(hero,backdrop);Add(hero,Box(new LinearGradientBrush(Color.FromArgb(223,22,27,31),Color.FromArgb(158,15,20,22),0)));
            Add(hero,Box(Contours.TaskbarTexture)).Opacity=.35;
            Add(hero,scene);
            var label=Stack();label.VerticalAlignment=V.Center;
            Add(label,Row(EndfieldLogo(32,Yellow),Pad(T("个人终端",22,White,true),12)));
            var summary=T("",14,White,true);Add(label,Pad(summary,0,14));
            Add(label,Pad(T("随主屏分辨率与缩放自动调整",12,Paper),0,5));
            Add(scene,Pad(label,24,0,10));
            var previewBackground=new Canvas();
            var sample=new Viewbox{Child=MenuSample(previewBackground),Stretch=Stretch.Uniform};
            Add(scene,sample,1);
            var settings=Stack();settings.VerticalAlignment=V.Center;
            var on=Switch("显示开始菜单按钮",p.LauncherOn,SetLauncherVisible);
            Add(settings,Row(T("显示开始菜单按钮",15,White,true),Pad(on,16)));
            Add(settings,Pad(T("保留原生开始菜单和 Win 键",12,Paper),0,7));
            Add(scene,Pad(settings,10,0,26),2);
            Add(wrap,PanelOf(hero,false,0));
            Action resize=delegate{
                var rc=Terminal.Fit(SystemParameters.WorkArea,p.TerminalScale);
                double dpi=System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width/SystemParameters.PrimaryScreenWidth;
                summary.Text=String.Format("{0:0} × {1:0} px   /   {2}%",rc.Width*dpi,rc.Height*dpi,p.TerminalScale);
                sample.Height=148*p.TerminalScale/98.0;
            };
            resize();Watch(resize);
            var columns=GridOf("* 14 *");var left=Stack();var right=Stack();
            LauncherControls(left);
            Add(left,Pad(Line(),0,14,0,3));
            var account=Stack();
            Add(account,Topline("菜单外观","APPEARANCE"));
            Add(account,SettingRow("菜单占比",Slide(p.TerminalScale,50,98,1," %",v=>{p.TerminalScale=v;resize();},162),null,42));
            var transparency=(StackPanel)Slide(p.TerminalTransparency,0,100,1," %",v=>{
                p.TerminalTransparency=v;
                previewBackground.Opacity=Terminal.BackdropOpacity(p);
                if(terminal!=null)terminal.UpdateMenuAppearance();
            },162);
            AutomationProperties.SetName(transparency.Children[0],"菜单背景透明度");
            transparency.ToolTip="向右拖动，背景和地形逐渐透明。文字和应用图标保持清晰。";
            Add(account,SettingRow("背景透明度",transparency,null,42));
            var blur=(StackPanel)Slide(p.TerminalBlur,0,100,1," %",v=>{
                p.TerminalBlur=v;
                frost.Radius=v*.45;
                if(terminal!=null)terminal.UpdateMenuAppearance();
            },162);
            AutomationProperties.SetName(blur.Children[0],"菜单磨砂程度");
            blur.ToolTip="向右拖动增强背景磨砂。设为 0% 关闭模糊，透明度保持不变。";
            Add(account,SettingRow("磨砂程度",blur,null,42));
            if(PlatformSupport.IsWindows10)
                Add(account,Pad(T(Win10FrostHint,12,Muted),0,0,0,5));
            Add(account,SettingRow("Windows 账户头像",Switch("显示 Windows 账户头像",p.TerminalPortrait,v=>{
                p.TerminalPortrait=v;Changed();if(v)LoadAccount();
            }),"关闭后显示通用头像，独立于灵动岛。",55));
            Add(left,account);
            var leftPanel=SectionPanel(focusSetting=="size"?"size":"launcher",left,16);
            Add(columns,leftPanel);
            var styles=Options(new[]{"环形终端","经典终端"},p.TerminalOrbit?0:1,i=>{
                if(p.TerminalOrbit==(i==0))return;
                p.TerminalOrbit=i==0;Changed();Navigate(16,true);
            });
            foreach(Button option in ((StackPanel)styles).Children)
                AutomationProperties.SetName(option,(string)option.Content);
            Add(right,Topline("终端样式","LAYOUT",styles));
            if(p.TerminalOrbit){
                var motion=Switch("菜单动效",p.TerminalMotion,v=>{p.TerminalMotion=v;Changed();});
                string hint=SystemParameters.HighContrast?"高对比度模式下菜单保持静止。":
                    SystemParameters.ClientAreaAnimation?"开合动画与鼠标视差，遵循系统动画设置。":"Windows 已关闭动画，菜单将保持静止。";
                Add(right,SettingRow("菜单动效",motion,hint,53));
            }else Add(right,T("使用原有的固定布局与十个快捷入口。",12,Muted));
            Add(right,Pad(Line(),0,10,0,3));
            Add(right,Topline("地形图棋子","FREQUENT APPS"));
            Add(right,SettingRow("棋子数量",Slide(p.TerminalPieces,5,10,1," 枚",v=>p.TerminalPieces=v,162),null,44));
            Add(right,SettingRow("按启动次数排列",Switch("按启动次数排列",p.TerminalFrequent,v=>{
                p.TerminalFrequent=v;Changed();if(v){LoadCatalog();RankApps();}else popular.Clear();
            }),"关闭后按右侧快捷访问的顺序显示。",53));
            var info=T("使用本机可用的应用启动次数。记录不足时用快捷入口补齐。排名与应用列表仅在本机处理。",12,Muted);
            info.TextWrapping=TextWrapping.Wrap;info.LineHeight=20;Add(right,Pad(info,0,6,0,14));
            Add(right,Line());
            var edit=ActionBtn("\uE70F","编辑入口",delegate{
                OpenTerminal();if(terminal!=null)terminal.EditPins();
            });
            AutomationProperties.SetName(edit,"编辑入口");
            Add(right,Topline("快捷访问","QUICK ACCESS",edit));
            Add(right,T(p.TerminalOrbit?"可更换右侧 10 个入口，向下滚动查看更多工具。":"右侧保留 10 个固定入口，可按喜好更换。",12,Muted));
            Add(columns,SectionPanel(focusSetting=="style"?"style":"pieces",right,16),2);
            Add(wrap,Pad(columns,0,14));
            Add(wrap,Pad(T(p.NativeLauncher?"点击系统图标打开个人终端，按 Esc 收起。监控面板仍可从右下角托盘打开。":"按住黄色按钮可直接拖到任务栏空白处。要排入应用之间，请切换到「系统图标」。",12,Muted),1,14));
            return wrap;
        }
    }
}
