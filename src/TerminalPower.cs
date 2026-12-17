using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay {
    internal partial class Main {
        // Only the production desktop connects this to the local OS. Preview
        // windows have no system actions. Tests use recording delegates.
        Action<PowerChoice> powerAction;
        Action<AccountChoice> accountAction;
        bool commandBusy;
        internal sealed partial class Terminal {
            Button powerKey,accountKey,flyoutAnchor;
            Grid flyout;
            Button[] flyoutButtons;
            static string ChoiceName(PowerChoice choice){
                return choice==PowerChoice.Sleep?"睡眠":choice==PowerChoice.Shutdown?"关机":"重启";
            }

            // Keep the flyout inside the same window so focus changes don't
            // dismiss the native taskbar window. The terminal's Viewbox also
            // handles the sizing and DPI of the power controls.
            Grid FlyoutSurface(Button anchor,bool centered,int count){
                HideFlyout(false);
                flyoutAnchor=anchor;
                var layer=flyout=new Grid();
                var shade=Box(B(centered?"#A5070A0D":"#65070A0D"));
                shade.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;HideFlyout(true);};
                Add(layer,shade);
                var panel=new Grid{ClipToBounds=true,Background=B("#FA181D21")};
                var texture=Box(Contours.TaskbarTexture);texture.Opacity=.25;
                Add(panel,texture);
                var frame=new Border{Child=panel,BorderBrush=B("#81969D9D"),BorderThickness=new Thickness(1)};
                if(centered){
                    frame.Width=366;frame.VerticalAlignment=V.Center;frame.HorizontalAlignment=H.Center;
                    Add(layer,frame);
                }else{
                    bool account=anchor==accountKey;
                    int bottom=orbit?466:account?485:499, marker=orbit?(account?138:67):account?116:49;
                    int height=51+55*count;
                    At(layer,frame,orbit?(account?106:42):account?82:26,bottom-height,232,height);
                    At(layer,Box(Yellow),marker-16,bottom-1,32,3);
                    At(layer,Symbol("M0 0 L14 0 L7 7Z",13,Yellow),marker-7,bottom+1,14,7);
                }
                KeyboardNavigation.SetTabNavigation(layer,KeyboardNavigationMode.Cycle);
                KeyboardNavigation.SetControlTabNavigation(layer,KeyboardNavigationMode.Cycle);
                Add(canvas,layer);return panel;
            }
            void HideFlyout(bool focus){
                if(flyout==null)return;
                canvas.Children.Remove(flyout);flyout=null;flyoutButtons=null;
                if(focus&&host.terminal==this)flyoutAnchor.Focus();
                flyoutAnchor=null;
            }
            internal void FocusMenu(){
                if(flyout!=null&&flyoutButtons!=null)flyoutButtons.First(b=>b.IsEnabled).Focus();
                else FocusSearch();
            }
            StackPanel BeginList(Button anchor,string heading,string code,int count){
                if(host.terminal!=this||host.closing||host.commandBusy)return null;
                if(flyout!=null){HideFlyout(true);return null;}
                var panel=FlyoutSurface(anchor,false,count);
                var list=Stack();Add(panel,Pad(list,10,0,10,8));
                var title=GridOf("8 * a");title.Height=44;
                Add(title,Box(Yellow,null,14,4));
                Add(title,Row(Pad(T(heading,16,White,true),6),Pad(T(code,11,Grey,true,Mono),10,3)),1);
                var close=Keycap("收起"+heading+"选项",Center(I("\uE711",14,Paper)),()=>HideFlyout(true),30,30);
                Add(title,close,2);Add(list,title);
                flyoutButtons=new Button[count+1];flyoutButtons[0]=close;
                return list;
            }
            void AddOption(StackPanel list,int index,string label,string glyph,Action action,
                           bool confirm=false,string disabled=null,string tip=null){
                var row=GridOf(disabled==null?"47 * 29":"47 * 76");row.Width=210;row.Height=51;
                Add(row,Center(I(glyph,20,Yellow)));
                Add(row,T(label,16,White,true),1);
                if(disabled!=null)Add(row,T(disabled,12,Grey),2);
                else if(confirm)Add(row,Center(I("\uE76C",12,Grey)),2);
                var layer=flyout;
                var key=Keycap(label,row,delegate{
                    if(flyout==layer&&disabled==null&&host.terminal==this&&!host.commandBusy&&!host.closing)action();
                },210,51,B("#B32D3438"));
                key.IsEnabled=disabled==null;
                if(tip!=null){
                    ToolTipService.SetShowOnDisabled(key,true);
                    key.ToolTip=tip;AutomationProperties.SetHelpText(key,tip);
                }
                flyoutButtons[index]=key;Add(list,Pad(key,0,0,0,4));
            }
            void ShowPower(){
                var list=BeginList(powerKey,"电源","POWER",3);
                if(list==null)return;
                bool sleep=LocalPower.CanSleep();
                AddOption(list,1,"睡眠","\uE708",()=>RunPower(PowerChoice.Sleep),false,
                    sleep?null:"系统不支持",sleep?null:"当前系统未提供可用的睡眠状态");
                AddOption(list,2,"关机","\uE7E8",()=>ConfirmPower(PowerChoice.Shutdown),true);
                AddOption(list,3,"重启","\uE777",()=>ConfirmPower(PowerChoice.Restart),true);
                FocusMenu();
            }
            void ShowAccount(){
                var list=BeginList(accountKey,"账户","ACCOUNT",4);
                if(list==null)return;
                bool allowed=LocalAccount.SwitchAllowed();
                AddOption(list,1,"锁屏","\uE72E",()=>RunAccount(AccountChoice.Lock,"锁屏"),
                    false,null,"锁定当前桌面，保留已打开的应用");
                AddOption(list,2,"切换用户","\uE748",delegate{
                    string message=LocalAccount.IsRemote?
                        "当前远程桌面将断开，应用会继续运行。请使用其他账户重新连接。":
                        "保持当前账户登录，前往 Windows 登录界面选择其他账户。远程连接可能中断。";
                    ConfirmAction("切换用户","\uE748",message,()=>RunAccount(AccountChoice.SwitchUser,"切换用户"));
                },true,allowed?null:"系统限制",allowed?null:"当前系统未开放快速用户切换");
                AddOption(list,3,"注销","\uF3B1",()=>ConfirmAction("注销","\uF3B1",
                    "将退出当前 Windows 账户并关闭此账户的应用。请先保存工作。",()=>RunAccount(AccountChoice.SignOut,"注销")),true);
                AddOption(list,4,"账户信息","\uE77B",()=>Go(()=>Windows("ms-settings:yourinfo")),
                    false,null,"打开 Windows 账户信息");
                FocusMenu();
            }
            void ConfirmPower(PowerChoice action){
                ConfirmAction(ChoiceName(action),action==PowerChoice.Shutdown?"\uE7E8":"\uE777",
                    "请先保存工作并关闭正在编辑的文件。",()=>RunPower(action));
            }
            void ConfirmAction(string name,string glyph,string message,Action submit){
                if(flyout==null||host.commandBusy||host.terminal!=this)return;
                var panel=FlyoutSurface(flyoutAnchor,true,0);
                var layer=flyout;
                var box=Stack();Add(panel,Pad(box,22,19,22,20));
                Add(box,Row(Center(I(glyph,21,Yellow)),Pad(T("确认"+name+"？",21,White,true),12)));
                var text=T(message,14,Paper);text.TextWrapping=TextWrapping.Wrap;text.LineHeight=22;
                Add(box,Pad(text,0,13,0,20));
                var cancel=Keycap("取消",Center(T("取消",15,White,true)),()=>HideFlyout(true),154,39,B("#FF394146"));
                var accept=Keycap("确认"+name,Center(T("确认"+name,15,Ink,true)),delegate{
                    if(flyout==layer)submit();
                },154,39,Yellow);
                Add(box,Row(cancel,Pad(accept,12)));
                flyoutButtons=new[]{cancel,accept};cancel.Focus();
            }
            void FlyoutKeys(KeyEventArgs e){
                if(e.Key==Key.Escape){
                    e.Handled=true;if(!e.IsRepeat)HideFlyout(true);return;
                }
                if(e.Key==Key.Down||e.Key==Key.Up||e.Key==Key.Left||e.Key==Key.Right){
                    var enabled=flyoutButtons.Where(b=>b.IsEnabled).ToArray();
                    int index=Array.FindIndex(enabled,b=>b.IsKeyboardFocusWithin);
                    int step=e.Key==Key.Down||e.Key==Key.Right?1:-1;
                    enabled[(Math.Max(0,index)+step+enabled.Length)%enabled.Length].Focus();
                    e.Handled=true;return;
                }
                // Standard button activation and tab order, never auto-repeat
                // an Enter/Space press across the menu and confirmation.
                if(e.Key==Key.Tab||e.Key==Key.System)return;
                if((e.Key==Key.Enter||e.Key==Key.Space)&&!e.IsRepeat&&flyout.IsKeyboardFocusWithin)return;
                e.Handled=true;
            }
            void RunPower(PowerChoice action){
                if(host.powerAction!=null)RunCommand(ChoiceName(action),()=>host.powerAction(action),false);
            }
            void RunAccount(AccountChoice choice,string name){
                if(host.accountAction!=null)RunCommand(name,()=>host.accountAction(choice),true);
            }
            async void RunCommand(string name,Action request,bool account){
                if(flyout==null||host.terminal!=this||host.commandBusy||host.closing)return;
                host.commandBusy=true;
                string failure=null;
                try{
                    host.Save();
                    Dismiss();
                    await Task.Run(request);
                }catch(NotSupportedException){failure=account?"当前系统不支持此操作。":"当前系统不支持睡眠。";}
                catch(UnauthorizedAccessException){failure="此操作受系统策略限制。";}
                catch(Win32Exception ex){
                    failure=ex.NativeErrorCode==5||ex.NativeErrorCode==1300||ex.NativeErrorCode==1314?
                        "当前账户没有执行此操作的权限。":ex.Message;
                }catch(Exception){failure=account?"请检查 Windows 的账户设置后重试。":"请检查 Windows 的电源设置后重试。";}
                finally{host.commandBusy=false;}
                if(failure!=null&&!host.closing)
                    MessageBox.Show("无法"+name+"。"+failure,account?"RELAY · 账户":"RELAY · 电源",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
    }
}
