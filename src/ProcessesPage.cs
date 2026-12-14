using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;

namespace Relay
{
    internal partial class Main
    {
        string query="";
        int processSort=2;
        bool processDescending=true;

        void OpenTaskManager(){
            try{
                using(var task=Process.Start(System.IO.Path.Combine(Environment.SystemDirectory,"Taskmgr.exe"))){}
            }catch(Exception){Notify("未能打开任务管理器，可按 Ctrl + Shift + Esc");}
        }
        static string CpuLabel(double value){
            return double.IsNaN(value)?"—":value.ToString("0.00")+" %";
        }
        void CopyProcess(ProcessRow row){
            if(row==null)return;
            try{
                Clipboard.SetText(row.Name+"\tPID "+row.Id+"\tCPU "+CpuLabel(row.Cpu)+"\t内存 "+
                                  row.Memory.ToString("0.0")+" MiB");
                Notify("已复制进程信息  ·  PID "+row.Id);
            }catch(Exception){Notify("无法访问剪贴板，请重试");}
        }

        const int ProcHeight=39;
        const string ProcWidths="* 90 164 192 56";
        sealed class ProcLine
        {
            public Button Button;
            public TextBlock Order, Name, Pid, Cpu, Ram;
            public Border CpuStrip, RamStrip;
            public ProcessRow Data, Pressed;
        }
        ProcLine MakeProcessLine(){
            var item=new ProcLine();
            var line=GridOf(ProcWidths);
            var name=GridOf("45 *");
            item.Order=Add(name,T("",12,Muted,false,Mono));
            item.Name=Add(name,T("",13,Ink,true),1);
            Add(line,Pad(name,18,0,8));
            item.Pid=Add(line,Pad(T("",14,Muted,false,Mono),10),1);
            for(int col=2;col<=3;col++){
                var field=GridOf("56 *");
                var strip=Box(col==2?B("#E4B90A"):B("#5D676C"),null,5,0);
                strip.HorizontalAlignment=H.Left;
                Add(field,Box(B("#180F171A"),strip,5,56));
                var figure=Add(field,T("",14,Ink,true,Din),1);
                figure.HorizontalAlignment=H.Right;
                if(col==2){item.Cpu=figure;item.CpuStrip=strip;}
                else{item.Ram=figure;item.RamStrip=strip;}
                Add(line,Pad(field,10,0,16),col);
            }
            var icon=I("\uE8C8",14,Muted);icon.HorizontalAlignment=H.Center;
            Add(line,icon,4);
            var rule=Box(B("#16000000"),null,1);rule.VerticalAlignment=V.Bottom;
            Add(line,rule);Grid.SetColumnSpan(rule,5);
            item.Button=Btn(line,delegate{
                CopyProcess(item.Pressed??item.Data);item.Pressed=null;
            },Ghost,Ink,ProcHeight,0);
            item.Button.HorizontalContentAlignment=H.Stretch;
            item.Button.PreviewMouseLeftButtonDown+=delegate{item.Pressed=item.Data;};
            item.Button.PreviewKeyDown+=delegate{item.Pressed=null;};
            item.Button.ToolTip="复制此行的进程名称、PID、CPU 占用率与内存工作集";
            return item;
        }

        FrameworkElement ProcessesPage(){
            // The outer shell scrolls other pages. Keep the controls fixed and
            // give this page its own scrollable viewport for the process list.
            var frame=GridOf("*");
            frame.SetBinding(FrameworkElement.HeightProperty,new Binding("ActualHeight"){Source=body});
            var layout=Add(frame,Pad(GridOf("*","56 76 10 *"),24,5,24,18));
            var manager=ActionBtn("\uE8A7","任务管理器",OpenTaskManager);
            manager.ToolTip="打开 Windows 任务管理器";
            var pause=ActionBtn(paused?"\uE768":"\uE769",paused?"继续采样":"暂停采样",TogglePause);
            pause.ToolTip="Ctrl + 空格";
            Add(layout,Topline("进程管理","PROCESSES",Row(pause,Pad(manager,8))));

            var summary=GridOf("* * * 264");
            var summaryLabels=new[]{"进程","线程","句柄"};
            var summaryKeys=new[]{"processes","threads","handles"};
            var stats=new TextBlock[3];
            for(int i=0;i<3;i++){
                var field=GridOf("a *");
                var key=T(summaryLabels[i],13,B("#D5DADA"));
                stats[i]=T("",24,i==0?Yellow:White,true,Din);
                Add(field,key);Add(field,Pad(stats[i],12,3),1);
                Add(summary,Pad(field,22,0,8),i);
                if(i>0)Add(summary,new Border{HorizontalAlignment=H.Left,Width=1,Height=24,Background=B("#42FFFFFF")},i);
            }
            var search=GridOf("32 * 32");
            search.Background=White;search.Height=34;
            var searchIcon=I("\uE721",14,Muted);searchIcon.HorizontalAlignment=H.Center;Add(search,searchIcon);
            var input=new TextBox{Text=query,FontFamily=Ya,FontSize=13,VerticalContentAlignment=V.Center,
                Background=Ghost,Foreground=Ink,BorderThickness=new Thickness(0),MaxLength=256};
            var hint=T("搜索进程名称或 PID",13,Muted);hint.IsHitTestVisible=false;
            Add(search,Pad(hint,3),1);Add(search,input,1);
            var clear=Add(search,Btn(I("\uE894",13,Muted),delegate{input.Clear();input.Focus();},Ghost,Ink,34,0),2);
            clear.ToolTip="清除搜索";
            System.Windows.Automation.AutomationProperties.SetName(input,"搜索进程名称或 PID");
            Add(summary,Pad(search,0,0,18),3);
            Add(layout,PanelOf(summary,true,0),0,1);

            var table=GridOf("*","42 * 36");
            Add(layout,PanelOf(table,false,0),0,3);
            var header=GridOf(ProcWidths);
            Add(table,Pad(header,0,0,8));
            var labels=new[]{"进程名称","PID","CPU 占用率","内存工作集"};
            var headings=new TextBlock[4];
            var arrows=new TextBlock[4];
            var count=T("",12,Muted,true,Mono);
            var help=T("单击列名排序    /    单击进程行复制信息",12,Muted);
            var bottom=GridOf("* a");
            Add(bottom,count);Add(bottom,help,1);
            Add(table,Pad(bottom,18,0,18),0,2);
            var canvas=new Canvas{Background=Ghost,ClipToBounds=true};
            var scroll=new ScrollViewer{Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Visible,CanContentScroll=false,Focusable=false};
            Add(table,scroll,0,1);
            var empty=T("",14,Muted);empty.HorizontalAlignment=H.Center;empty.IsHitTestVisible=false;
            Add(table,empty,0,1);
            var rows=new List<ProcessRow>();
            var pool=new List<ProcLine>();
            double peakCpu=0,peakRam=0;
            Brush alternate=B("#0A202428");
            // Recycle only the visible rows. Updating values never replaces the
            // search box, focus, or the scrolling element.
            Action paint=delegate{
                int first=(int)(scroll.VerticalOffset/ProcHeight);
                int visible=Math.Min(rows.Count-first,(int)Math.Ceiling(scroll.ViewportHeight/ProcHeight)+1);
                double width=scroll.ViewportWidth;
                if(width<=0)return;
                while(pool.Count<visible){
                    var next=MakeProcessLine();pool.Add(next);Add(canvas,next.Button);
                }
                for(int i=0;i<pool.Count;i++){
                    var item=pool[i];
                    if(i>=visible){item.Button.Visibility=Visibility.Collapsed;continue;}
                    int index=first+i;
                    var r=rows[index];
                    item.Button.Visibility=Visibility.Visible;
                    item.Button.Width=width;Canvas.SetTop(item.Button,index*ProcHeight);
                    item.Button.Background=index%2==0?alternate:Ghost;
                    item.Order.Text=(index+1).ToString("00");
                    item.Data=r;
                    item.Name.Text=r.Name;item.Name.ToolTip=r.Name;
                    item.Pid.Text=r.Id.ToString();
                    item.Cpu.Text=CpuLabel(r.Cpu);
                    item.Ram.Text=r.Memory.ToString("0.0")+" MiB";
                    item.CpuStrip.Width=peakCpu>0 && r.Cpu>0?56*r.Cpu/peakCpu:0;
                    item.RamStrip.Width=peakRam>0?56*r.Memory/peakRam:0;
                }
            };
            Action update=delegate{
                string filter=query.Trim();
                rows.Clear();peakCpu=peakRam=0;
                foreach(var r in current.Processes){
                    if(r.Id==0 || (filter.Length>0 && r.Name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)<0 &&
                                  !r.Id.ToString().Contains(filter)))continue;
                    rows.Add(r);
                    if(r.Cpu>peakCpu)peakCpu=r.Cpu;
                    if(r.Memory>peakRam)peakRam=r.Memory;
                }
                rows.Sort(delegate(ProcessRow x,ProcessRow y){
                    if(processSort==2 && double.IsNaN(x.Cpu)!=double.IsNaN(y.Cpu))return double.IsNaN(x.Cpu)?1:-1;
                    int cmp=processSort==0?StringComparer.OrdinalIgnoreCase.Compare(x.Name,y.Name):
                            processSort==1?x.Id.CompareTo(y.Id):
                            processSort==2?x.Cpu.CompareTo(y.Cpu):x.Memory.CompareTo(y.Memory);
                    if(cmp==0)return x.Id.CompareTo(y.Id);
                    return processDescending?-cmp:cmp;
                });
                for(int i=0;i<stats.Length;i++)stats[i].Text=Val(summaryKeys[i]);
                for(int i=0;i<headings.Length;i++){
                    headings[i].Foreground=i==processSort?Ink:Muted;
                    arrows[i].Text=i==processSort?(processDescending?"\uE74B":"\uE74A"):"";
                }
                hint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
                clear.Visibility=query.Length>0?Visibility.Visible:Visibility.Hidden;
                count.Text="显示 "+rows.Count+" / "+current.Processes.Count+" 个进程";
                empty.Text=rows.Count>0?"":current.Processes.Count>0?"未找到匹配的进程":
                           paused?"继续采样后可获取进程列表":"正在读取进程列表…";
                canvas.Height=rows.Count*ProcHeight;
                paint();
            };
            for(int i=0;i<labels.Length;i++){
                int col=i;headings[i]=T(labels[i],13,Muted,true);arrows[i]=I("",13,Ink);
                var button=Btn(Row(headings[i],Pad(arrows[i],7)),delegate{
                    processDescending=col==processSort?!processDescending:col>=2;
                    processSort=col;scroll.ScrollToTop();update();
                },Ghost,Ink,40,i==0?18:10);
                button.HorizontalContentAlignment=H.Left;
                button.ToolTip="按"+labels[i]+"排序"+(i>=2?"，色条相对于筛选后的最高值":"");
                Add(header,button,i);
            }
            var copy=T("复制",12,Muted);copy.HorizontalAlignment=H.Center;Add(header,copy,4);
            input.TextChanged+=delegate{query=input.Text;scroll.ScrollToTop();update();};
            frame.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){
                    input.Focus();input.SelectAll();e.Handled=true;
                }
            };
            scroll.ScrollChanged+=delegate{paint();};
            Watch(update);
            return frame;
        }
    }
}
