using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

namespace Relay
{
    internal partial class Main
    {
        const int OnMini=1, OnBar=2, OnIsland=4;
        readonly DispatcherTimer peripheralTimer=new DispatcherTimer(DispatcherPriority.Background);
        List<PeripheralBattery> peripherals=new List<PeripheralBattery>();
        DateTime peripheralUpdated;
        bool peripheralBusy;
        int peripheralEpoch,peripheralReturn=5;

        void StartPeripherals()
        {
            peripheralTimer.Tick+=delegate { ScanPeripherals(); };
            SetPeripheralTimer();
            ScanPeripherals();
        }
        void SetPeripheralTimer()
        {
            peripheralTimer.Interval=TimeSpan.FromSeconds(p.PeripheralSeconds);
            peripheralTimer.IsEnabled=p.PeripheralEnabled && started && !test && !closing;
        }
        void ScanPeripherals()
        {
            if(test||closing||!started||!p.PeripheralEnabled||paused)return;
            if(peripheralBusy)
            {
                // Do not keep displaying old percentages if the device service hangs.
                if(peripherals.Count>0 && DateTime.Now-peripheralUpdated>TimeSpan.FromSeconds(2*p.PeripheralSeconds+4))
                {
                    peripherals.Clear();
                    peripheralEpoch++;
                    ApplyPeripheralChanges(true);
                }
                return;
            }
            int revision=peripheralEpoch;
            peripheralBusy=true;
            if(page==19)RefreshUI();
            ThreadPool.QueueUserWorkItem(delegate {
                List<PeripheralBattery> rows;
                try { rows=PeripheralReader.Read(); }
                catch { rows=new List<PeripheralBattery>(); }
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    peripheralBusy=false;
                    if(closing||paused||!p.PeripheralEnabled)return;
                    if(revision!=peripheralEpoch){ScanPeripherals();return;}
                    peripheralUpdated=DateTime.Now;
                    bool changed=!peripherals.Select(b=>b.Key+":"+b.Valid+":"+b.Name).SequenceEqual(
                        rows.Select(b=>b.Key+":"+b.Valid+":"+b.Name));
                    peripherals=rows;
                    ApplyPeripheralChanges(changed);
                }));
            });
        }

        void ApplyPeripheralChanges(bool layout)
        {
            if(started && !test)
            {
                if(p.MiniOn)UpdateMini();
                UpdateBar();
                if(layout)ConfigureIsland(); else DrawIsland();
            }
            if(page==19){if(layout)Navigate(19,true);else RefreshUI();}
            else if(IsVisible && (page==5||page==12||page==10||page==4))
            {
                if(layout && page!=10 && (page!=5||settingsQuery==null||settingsQuery.Text.Length==0))Navigate(page,true);
                else RefreshUI();
            }
        }

        int PeripheralMask(PeripheralBattery device)
        {
            int mask;
            return p.PeripheralViews.TryGetValue(device.Key,out mask)?mask&7:7;
        }
        List<PeripheralBattery> ForSurface(int mask)
        {
            return peripherals.Where(b=>p.PeripheralEnabled && b.Visible && (PeripheralMask(b)&mask)!=0).ToList();
        }
        List<PeripheralBattery> MiniBatteries(){return p.PeripheralMini?ForSurface(OnMini):new List<PeripheralBattery>();}
        List<PeripheralBattery> BarBatteries(){return p.PeripheralBar?ForSurface(OnBar):new List<PeripheralBattery>();}
        List<PeripheralBattery> IslandBatteries(){return ForSurface(OnIsland);}

        internal static void AppendPeripheralReadings(List<KeyValuePair<string,string>> data,
            List<PeripheralBattery> entries,bool paused)
        {
            var numbers=new Dictionary<string,int>();
            foreach(var device in entries)
            {
                string label=device.Label;
                if(entries.Count(b=>b.Label==label)>1)
                {
                    int index;
                    numbers.TryGetValue(label,out index);
                    numbers[label]=++index;
                    label+=index;
                }
                data.Add(new KeyValuePair<string,string>(label,paused?"Ⅱ":
                    (device.Charging==true?"⚡":"")+device.Readout));
            }
        }
        internal void OpenPeripherals(int from)
        {
            peripheralReturn=from;
            Navigate(19);
            if(peripheralUpdated==default(DateTime) || (DateTime.Now-peripheralUpdated).TotalSeconds>=2)
                ScanPeripherals();
        }
    }
}
