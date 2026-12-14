using System.Runtime.InteropServices;

namespace Relay
{
    internal sealed class IslandBattery
    {
        internal readonly bool HasBattery, Charging, PresenceKnown;
        internal readonly bool? PluggedIn;
        internal readonly int Percent, Minutes, Seconds;

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            internal byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            internal int BatteryLifeTime, BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool GetSystemPowerStatus(out PowerStatus status);

        internal static IslandBattery Read()
        {
            PowerStatus power;
            return GetSystemPowerStatus(out power)
                ? new IslandBattery(power.ACLineStatus, power.BatteryFlag, power.BatteryLifePercent, power.BatteryLifeTime)
                : new IslandBattery(255, 255, 255, -1);
        }

        internal IslandBattery(byte line, byte flags, byte percent, int seconds)
        {
            PluggedIn = line == 0 ? false : line == 1 ? true : (bool?)null;
            // 0xff is an unknown status, not a combination of all flags.
            bool knownFlags = flags != 255;
            bool absent = knownFlags && (flags & 128) != 0;
            HasBattery = !absent && (knownFlags || percent <= 100 || (seconds >= 0 && PluggedIn == false));
            PresenceKnown = absent || HasBattery;
            Charging = HasBattery && knownFlags && (flags & 8) != 0 && PluggedIn != false;
            Percent = HasBattery && percent <= 100 ? percent : -1;
            // Windows estimates discharge time, never time until fully charged.
            Seconds = HasBattery && PluggedIn != true && !Charging && seconds >= 0 ? seconds : -1;
            Minutes = Seconds >= 0 ? Seconds / 60 : -1;
        }

        internal string Status
        {
            get
            {
                if (!PresenceKnown) return "电池状态未知";
                if (!HasBattery) return "未安装电池";
                if (Charging) return "正在充电";
                if (PluggedIn == true) return Percent == 100 ? "已充满" : "已接通电源";
                return PluggedIn == false ? "电池供电" : "供电状态未知";
            }
        }
    }
}
