using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Relay
{
    internal partial class Main
    {
        // A settings detail can be opened from multiple tools. Local refreshes
        // and preset changes keep the caller so the back button and Esc agree.
        int brandReturn=5;
        int metricOwner, metricReturn, glassReturn=5, galleryReturn=5, avatarReturn=10;
        TextBox settingsQuery;
        string focusSetting;
        void GoToSection(int destination,string section){
            focusSetting=section;
            try{Navigate(destination);}
            finally{focusSetting=null;}
        }
        Border SectionPanel(string section,UIElement content,double padding){
            var panel=PanelOf(content,false,padding);
            if(focusSetting!=section)return panel;
            var rim=new SolidColorBrush(Color.FromArgb(169,255,255,255));
            panel.BorderBrush=rim;
            panel.Loaded+=delegate{
                panel.BringIntoView();
                var pulse=new System.Windows.Media.Animation.ColorAnimation(
                    Color.FromRgb(255,202,0),rim.Color,TimeSpan.FromMilliseconds(1800));
                pulse.BeginTime=TimeSpan.FromMilliseconds(180);
                pulse.FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop;
                rim.BeginAnimation(SolidColorBrush.ColorProperty,pulse);
            };
            return panel;
        }
        int CurrentSection(){
            if(page==19)return peripheralReturn;
            if(page==18)return 10;
            if(page==17)return weatherReturn;
            if(page==3)return metricOwner;
            if(page==11)return 10;
            if(page==16||page==12||page==4||page==10||page<3)return page;
            return 5;
        }
        FrameworkElement BuildPage(){
            switch(page){
                case 0:return Overview();
                case 1:return DetailPage();
                case 2:return ProcessesPage();
                case 3:return Choices();
                case 4:return TaskbarPage();
                case 6:return GalleryPage();
                case 7:return FrameEditor();
                case 8:return SensorPage();
                case 9:return LiquidPage();
                case 10:return IslandPage();
                case 11:return AvatarPage();
                case 12:return DesktopSettings();
                case 13:return PanelSettings();
                case 14:return BrandingPage();
                case 15:return GeneralSettings();
                case 16:return TerminalSettings();
                case 17:return WeatherSettings();
                case 18:return LyricSettings();
                case 19:return PeripheralSettings();
                default:return Settings();
            }
        }
        void OpenBranding(){brandReturn=page;Navigate(14);}
        void OpenMetrics(int owner){OpenMetrics(owner,page);}
        void OpenMetrics(int owner,int from){
            metricOwner=owner;metricReturn=from;selectGroup=-1;Navigate(3);
        }
        void BackFromMetrics(){Navigate(metricReturn);}
        internal void OpenOptics(int from){glassReturn=from;Navigate(9);}
        void GalleryFor(int from){galleryReturn=from;PrepareGallery();}
        void OpenGallery(){GalleryFor(5);}
        void ReturnPage(){
            switch(page){
                case 0:Hide();return;
                case 1:case 2:case 5:Navigate(0);return;
                case 3:BackFromMetrics();return;
                case 6:Navigate(galleryReturn);return;
                case 7:Navigate(6);return;
                case 9:Navigate(glassReturn);return;
                case 11:Navigate(avatarReturn);return;
                case 14:Navigate(brandReturn);return;
                case 17:Navigate(weatherReturn);return;
                case 18:Navigate(10);return;
                case 19:Navigate(peripheralReturn);return;
                default:Navigate(5);return;
            }
        }
        static string ReturnLabel(int parent){
            switch(parent){
                case 0:return "返回总览";
                case 4:return "返回任务栏";
                case 10:return "返回灵动岛";
                case 12:return "返回桌面工具";
                case 13:return "返回主面板外观";
                default:return "返回设置";
            }
        }
        Button BackButton(int parent=5){
            string title=ReturnLabel(parent);
            var button=ActionBtn("\uE72B",title,ReturnPage);
            AutomationProperties.SetName(button,title);button.ToolTip=title+"    Esc";
            return button;
        }
        Button MetricButton(int owner){
            var button=ActionBtn("\uE9E9","选择指标",()=>OpenMetrics(owner),true);
            AutomationProperties.SetName(button,"选择指标");return button;
        }
        void SetStrip(bool enabled){
            p.BarOn=enabled;Changed();ConfigureBar();
            if(page==4||page==5||page==3&&metricOwner==4)Navigate(page,true);
        }
        void SetIslandVisible(bool enabled){
            p.IslandOn=enabled;ConfigureIsland(true);Changed();
            if(page==5||page==10)Navigate(page,true);
        }
    }
}
