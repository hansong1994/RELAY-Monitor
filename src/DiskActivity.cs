using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Relay
{
    // Activity belongs to a drive letter, even if several volumes share a disk.
    // One PDH query gives every eligible volume the same sampling interval.
    internal sealed class DiskActivity : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct CounterValue { public uint Status; public double Number; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhRemoveCounter(IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("kernel32.dll")]
        static extern uint GetLogicalDrives();

        readonly object gate = new object();
        readonly IntPtr[] handles = new IntPtr[26];
        IntPtr query;
        uint drives, primed;
        int last = -1, untilRescan;
        bool disposed;

        static string Letter(int i) { return (char)('A' + i) + ":"; }

        static bool IsLocal(int i)
        {
            try
            {
                var drive = new DriveInfo(Letter(i));
                var type = drive.DriveType;
                return type == DriveType.Fixed || (type == DriveType.Removable && drive.IsReady);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void UpdateVolumes(uint mask)
        {
            for (int i = 0; i < handles.Length; ++i)
            {
                uint bit = 1u << i;
                bool wanted = (mask & bit) != 0 && IsLocal(i);
                if (wanted == (handles[i] != IntPtr.Zero)) continue;
                primed &= ~bit;
                if (!wanted)
                {
                    PdhRemoveCounter(handles[i]);
                    handles[i] = IntPtr.Zero;
                    continue;
                }
                IntPtr counter;
                string path = @"\LogicalDisk(" + Letter(i) + @")\% Idle Time";
                if (PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter) == 0)
                    handles[i] = counter;
            }
            drives = mask;
            untilRescan = 10;
        }

        internal bool TryRead(out string label, out double percent)
        {
            lock (gate)
            {
                label = "";
                percent = double.NaN;
                if (disposed) return false;
                if (query == IntPtr.Zero && PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return false;
                uint mask = GetLogicalDrives();
                if (mask != drives || --untilRescan <= 0) UpdateVolumes(mask);
                if (PdhCollectQueryData(query) != 0) { CloseQuery(); return false; }

                int best = -1;
                for (int i = 0; i < handles.Length; ++i)
                {
                    if (handles[i] == IntPtr.Zero) continue;
                    uint bit = 1u << i;
                    if ((primed & bit) == 0) { primed |= bit; continue; }
                    CounterValue value;
                    if (PdhGetFormattedCounterValue(handles[i], 0x200, IntPtr.Zero, out value) != 0 ||
                        value.Status > 1 || double.IsNaN(value.Number) || double.IsInfinity(value.Number)) continue;
                    double active = Math.Max(0, Math.Min(100, 100 - value.Number));
                    if (best < 0 || active > percent || (active == percent && i == last))
                    {
                        best = i;
                        percent = active;
                    }
                }
                if (best < 0) return false;
                last = best;
                label = Letter(best);
                return true;
            }
        }

        internal void ResetInterval() { lock(gate) primed=0; }

        void CloseQuery()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = IntPtr.Zero;
            Array.Clear(handles, 0, handles.Length);
            primed = drives = 0;
            untilRescan = 0;
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                CloseQuery();
            }
        }
    }
}
