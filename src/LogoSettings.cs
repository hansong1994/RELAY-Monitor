using System;
using System.Globalization;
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
        readonly SolidColorBrush logoInk=new SolidColorBrush();
        System.Drawing.Icon tintedTrayIcon;
        Color trayInk;

        // Dragging a slider updates WPF immediately. Coalesce shell icon
        // replacements with the existing deferred preference write.
        void SyncTrayLogo(){
            if(tray==null||closing)return;
            if(SyncCustomTray())return;
            if(p.LogoInTray&&tintedTrayIcon!=null&&trayInk==logoInk.Color)return;
            if(!p.LogoInTray&&tintedTrayIcon==null)return;
            System.Drawing.Icon next=null;
            try{
                if(p.LogoInTray)next=LogoIcon.Create(logoInk.Color);
                tray.Icon=next??trayIcon;
                var old=tintedTrayIcon;
                tintedTrayIcon=next;next=null;trayInk=logoInk.Color;
                if(old!=null)old.Dispose();
            }catch(Exception){
                if(next!=null)next.Dispose();
                Notify("暂时无法更改托盘图标，面板颜色已保留");
            }
        }

        static string LogoNumber(double v){return v.ToString("0.#",CultureInfo.InvariantCulture);}
        static bool LogoValue(string text,double max,out double value){
            text=text.Trim().TrimEnd('°','%').Replace(',','.');
            return double.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)
                &&value>=0&&value<=max;
        }

        FrameworkElement LogoSettings(){
            var panel=Stack();
            var header=GridOf("a a * a a");header.Height=42;
            Add(header,Row(Box(Yellow,null,16,4),Pad(T("终末地 Logo",16,Ink,true),10),Pad(T("HSB",12,Muted,true,Mono),11)));
            var sample=Box(logoInk,null,16,21);sample.BorderThickness=new Thickness(1);sample.BorderBrush=B("#38202224");
            var hex=T("",14,Ink,true,Mono);
            Add(header,Pad(Row(sample,Pad(hex,7)),20),1);
            var sync=Switch("同步托盘图标",p.LogoInTray,on=>{p.LogoInTray=on;SyncTrayLogo();if(refreshBrand!=null)refreshBrand();Changed();});
            sync.IsEnabled=p.AppIconMode==0;
            sync.ToolTip=sync.IsEnabled?"托盘图标跟随 Logo 颜色":"使用自定义图标时，托盘会自动同步应用图标";
            if(sync.IsEnabled)Add(header,Row(T("同步托盘图标",13,Ink,true),Pad(sync,9)),3);
            else Add(header,T("托盘已同步应用图标",12,Muted),3);
            Add(panel,header);

            var columns=GridOf("318 24 *");columns.Height=112;
            var preview=Mini.Preview(artwork.Banner(p,columns,true),p.WidgetPin,logoInk);
            preview.VerticalAlignment=V.Center;preview.IsHitTestVisible=false;
            Add(columns,preview);
            var rows=GridOf("*","* * *");Add(columns,rows,2);Add(panel,columns);
            string[] name={"色相","饱和度","亮度"};
            var sliders=new Slider[3];
            var input=new TextBox[3];
            var range=new[]{360d,100d,100d};
            var hue=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            for(int j=0;j<=6;j++)hue.GradientStops.Add(new GradientStop(LogoColor.Hsb(j*60,100,100),j/6d));
            hue.Freeze();
            var sat=new LinearGradientBrush(Colors.White,Colors.Red,0);
            var bright=new LinearGradientBrush(Colors.Black,Colors.White,0);
            var gradients=new Brush[]{hue,sat,bright};
            var values=new[]{p.LogoHue,p.LogoSaturation,p.LogoBrightness};
            var border=B("#45212428");
            for(int i=0;i<3;i++){
                var line=GridOf("25 53 * 60 21");Add(rows,line,0,i);
                Add(line,T("HSB"[i].ToString(),15,Ink,true,Mono));
                Add(line,T(name[i],14,Ink,true),1);
                string title="Logo "+name[i], unit=i==0?"°":"%";
                var slider=sliders[i]=new Slider{Style=(Style)FindResource("LogoSlider"),Background=gradients[i],
                    Minimum=0,Maximum=range[i],TickFrequency=.1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,
                    SmallChange=1,LargeChange=i==0?15:5,VerticalAlignment=V.Center};
                AutomationProperties.SetName(slider,title);
                Add(line,Pad(slider,4,0,14),2);
                var box=input[i]=new TextBox{FontFamily=Mono,FontSize=14,FontWeight=FontWeights.Bold,Background=B("#C8FFFFFF"),
                    Foreground=Ink,BorderBrush=border,BorderThickness=new Thickness(1),Height=27,VerticalAlignment=V.Center,
                    VerticalContentAlignment=V.Center,TextAlignment=TextAlignment.Center,MaxLength=8,IsUndoEnabled=false};
                InputMethod.SetIsInputMethodEnabled(box,false);
                AutomationProperties.SetName(box,title+"数值");
                box.ToolTip="输入 0–"+range[i]+unit+"，支持一位小数。按 Enter 确认，Esc 撤销输入。";
                Add(line,box,3);
                Add(line,Pad(T(unit,14,Ink,true,Mono),6),4);
            }

            bool painting=false;
            Action<int> paint=delegate(int typing){
                painting=true;
                try{
                    logoInk.Color=LogoColor.Hsb(values[0],values[1],values[2]);
                    var c=logoInk.Color;
                    hex.Text=String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);
                    sat.GradientStops[0].Color=LogoColor.Hsb(values[0],0,values[2]);
                    sat.GradientStops[1].Color=LogoColor.Hsb(values[0],100,values[2]);
                    bright.GradientStops[1].Color=LogoColor.Hsb(values[0],values[1],100);
                    for(int k=0;k<3;k++){
                        sliders[k].Value=values[k];
                        if(k!=typing){
                            input[k].Text=LogoNumber(values[k]);
                            input[k].BorderBrush=border;
                        }
                    }
                }finally{painting=false;}
            };
            Action<int> apply=delegate(int typing){
                p.LogoHue=values[0];p.LogoSaturation=values[1];p.LogoBrightness=values[2];
                paint(typing);if(p.AppIconMode==1)PaintAppIcon();else if(refreshBrand!=null&&p.AppIconMode==0)refreshBrand();Changed();
            };
            for(int i=0;i<3;i++){
                int index=i;
                var box=input[i];
                double before=values[i];
                sliders[i].ValueChanged+=(s,e)=>{
                    if(painting)return;
                    values[index]=LogoColor.Limit(e.NewValue,range[index],values[index]);
                    apply(-1);
                };
                box.GotKeyboardFocus+=delegate{before=values[index];box.SelectAll();};
                box.PreviewMouseLeftButtonDown+=(s,e)=>{
                    if(!box.IsKeyboardFocusWithin){e.Handled=true;box.Focus();}
                };
                box.TextChanged+=delegate{
                    if(painting)return;
                    double number;
                    bool valid=LogoValue(box.Text,range[index],out number);
                    box.BorderBrush=valid?border:AlarmRed;
                    if(!valid)return;
                    values[index]=LogoColor.Limit(number,range[index],before);
                    apply(index);
                };
                Action<bool> finish=delegate(bool cancel){
                    double number;
                    if(cancel||!LogoValue(box.Text,range[index],out number)){
                        values[index]=before;
                        if(!cancel)Notify(name[index]+"超出范围或格式有误，已还原");
                    }else values[index]=LogoColor.Limit(number,range[index],before);
                    before=values[index];
                    apply(-1);
                };
                box.LostKeyboardFocus+=delegate{finish(false);};
                box.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Enter||e.Key==Key.Escape){
                        e.Handled=true;finish(e.Key==Key.Escape);box.SelectAll();
                    }else if(e.Key==Key.Up||e.Key==Key.Down){
                        double step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?.1:1;
                        values[index]=LogoColor.Limit(values[index]+(e.Key==Key.Up?step:-step),range[index],before);
                        apply(-1);box.SelectAll();e.Handled=true;
                    }
                };
            }
            var reset=ActionBtn("\uE777","恢复默认色",delegate{
                values[0]=LogoColor.DefaultH;values[1]=LogoColor.DefaultS;values[2]=LogoColor.DefaultB;apply(-1);
            });
            AutomationProperties.SetName(reset,"恢复默认色");Add(header,Pad(reset,18),4);
            paint(-1);
            return PanelOf(Pad(panel,15,7,15,10),false,0);
        }
    }
}
