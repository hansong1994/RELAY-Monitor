using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Relay
{
    // No enumeration, shortcut creation or registry writes. Only an installed
    // build with the recorded checksum can update its two known shell links.
    internal static class IconLinks
    {
        private const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Relay.Monitor";
        private const string LinkName = "RELAY 界标.lnk";
        private const string Description = "RELAY 界标 · 系统性能监视器";
        private static readonly Lazy<string> ImageHash =
            new Lazy<string>(() => Digest(typeof(IconLinks).Assembly.Location));

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static bool Regular(string path)
        {
            return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
        }

        private static string Digest(string path)
        {
            using (var file = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "");
        }

        private static int ManagedLinks(string folder, string app)
        {
            if (!Same(typeof(IconLinks).Assembly.Location, app) || !Regular(app)) return 0;
            using (var key = Registry.CurrentUser.OpenSubKey(Entry))
            {
                if (key == null || !Same(key.GetValue("InstallLocation") as string, folder) ||
                    !Same(key.GetValue("UninstallString") as string, "\"" + Path.Combine(folder, "Uninstall.exe") + "\""))
                    return 0;
                object flags = key.GetValue("ShortcutFlags");
                string[] payload = key.GetValue("Payload") as string[];
                if (!(flags is int) || (int)flags < 1 || (int)flags > 3 || payload == null) return 0;
                string expected = "Relay.exe|" + new FileInfo(app).Length.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                                  "|" + ImageHash.Value;
                return Array.Exists(payload, line => Same(line, expected)) ? (int)flags : 0;
            }
        }

        // 0 for a portable build or no eligible links. -1 means at least one
        // update failed. Never prevent a window or tray icon from changing.
        internal static int Sync(bool custom)
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local) || !Same(Prefs.Folder, Path.Combine(local, "RelayMonitor"))) return 0;
                string folder = Path.GetDirectoryName(typeof(IconLinks).Assembly.Location);
                if (string.IsNullOrEmpty(folder)) return 0;
                string app = Path.Combine(folder, "Relay.exe");
                int flags = ManagedLinks(folder, app);
                if (flags == 0) return 0;
                return SyncOwned(flags, app, Path.Combine(Prefs.Folder, "AppIcon.ico"),
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), custom, true);
            }
            catch (Exception) { return -1; }
        }

        private static int SyncOwned(int flags, string app, string icon, string menu, string desktop,
                                     bool custom, bool notify)
        {
            if (custom)
            {
                if (!Regular(icon)) return -1;
                using (var reader = new BinaryReader(File.OpenRead(icon)))
                {
                    long length = reader.BaseStream.Length;
                    if (length < 22 || length > 4194304 || reader.ReadUInt32() != 65536) return -1;
                    int n = reader.ReadUInt16();
                    if (n < 1 || n > 64 || length < 6 + n * 16) return -1;
                    for (int i = 0; i < n; i++)
                    {
                        reader.ReadUInt64();
                        long bytes = reader.ReadUInt32(), offset = reader.ReadUInt32();
                        if (bytes < 16 || offset < 6 + n * 16 || offset + bytes > length) return -1;
                    }
                }
                if (notify) Refresh(icon);
            }
            int count = 0;
            bool failed = false;
            for (int i = 0; i < 2; i++)
            {
                string directory = i == 0 ? menu : desktop;
                if ((flags & (1 << i)) == 0 || string.IsNullOrEmpty(directory)) continue;
                try
                {
                    string link = Path.Combine(directory, LinkName);
                    if (Update(link, app, icon, custom))
                    {
                        if (notify) Refresh(link);
                        count++;
                    }
                }
                catch (Exception) { failed = true; }
            }
            return failed ? -1 : count;
        }

        private static bool Owned(IShellLink link, string app, string icon, out string current)
        {
            current = null;
            var value = new StringBuilder(32768);
            // Read the stored path without Resolve(), search or target repair.
            link.GetPath(value, value.Capacity, IntPtr.Zero, 4);
            if (!Same(value.ToString(), app)) return false;
            link.GetDescription(value.Clear(), 32768);
            if (value.ToString() != Description) return false;
            link.GetWorkingDirectory(value.Clear(), 32768);
            if (!Same(value.ToString(), Path.GetDirectoryName(app))) return false;
            link.GetArguments(value.Clear(), 32768);
            if (value.Length != 0) return false;
            int index;
            link.GetIconLocation(value.Clear(), 32768, out index);
            current = value.ToString();
            return index == 0 && (Same(current, app) || Same(current, icon));
        }

        private static bool Update(string path, string app, string icon, bool custom)
        {
            if (!Regular(path) || new FileInfo(path).Length > 1048576) return false;
            string original = Digest(path);
            string temp = Path.Combine(Path.GetDirectoryName(path), ".relay-" + Guid.NewGuid().ToString("N") + ".lnk");
            string desired = custom ? icon : app;
            bool created = false;
            try
            {
                var link = (IShellLink)new ShellLink();
                try
                {
                    var file = (IPersistFile)link;
                    file.Load(path, 0);
                    string current;
                    if (!Owned(link, app, icon, out current)) return false;
                    if (Same(current, desired)) return true;
                    // Stage only verified changes. Saving in place can alter
                    // another link via a hard link or truncate it on failure.
                    File.Copy(path, temp, false);
                    created = true;
                    if (!Regular(temp) || !Same(original, Digest(temp))) return false;
                    link.SetIconLocation(desired, 0);
                    file.Save(temp, true);
                    file.Load(temp, 0);
                    if (!Owned(link, app, icon, out current) || !Same(current, desired)) return false;
                }
                finally { Marshal.FinalReleaseComObject(link); }
                if (!Regular(path) || !Same(original, Digest(path))) return false;
                File.Replace(temp, path, null);
                created = false;
                return true;
            }
            finally { if (created) File.Delete(temp); }
        }

        private static void Refresh(string item)
        {
            // SHCNE_UPDATEITEM | SHCNF_PATHW | SHCNF_FLUSHNOWAIT, never a
            // machine-wide icon-cache reset or Explorer restart.
            SHChangeNotify(0x2000, 0x2005, item, IntPtr.Zero);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern void SHChangeNotify(int change, uint flags, string item, IntPtr other);

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size, IntPtr find, int flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        }
    }
}
