using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace RelaySetup
{
    internal static class Shell
    {
        internal const string Version = Relay.PlatformSupport.Release;
        private const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Relay.Monitor";
        private const string Startup = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Link = "RELAY 界标.lnk";
        internal static string Folder { get; private set; }
        private static string App { get { return Path.Combine(Folder, "Relay.exe"); } }
        private static readonly string DesktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Link);
        private static readonly string MenuLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Link);
        private static readonly string CustomIcon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RelayMonitor", "AppIcon.ico");

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        internal static Payload Installed()
        {
            int ignored;
            return Installed(out ignored);
        }

        private static Payload Installed(out int links)
        {
            links = 0;
            using (var key = Registry.CurrentUser.OpenSubKey(Entry))
            {
                if (key == null) { Folder = InstallPath.Default; return new Payload(null); }
                string path = InstallPath.Normalize(key.GetValue("InstallLocation") as string);
                if (key.SubKeyCount != 0 || !Same(key.GetValue("UninstallString") as string,
                    "\"" + Path.Combine(path, "Uninstall.exe") + "\""))
                    throw new InvalidDataException("安装路径与卸载记录不一致，未修改任何文件。");
                Folder = path;
                var lines = key.GetValue("Payload") as string[];
                if (lines == null || lines.Length == 0) throw new InvalidDataException("缺少安装记录，请检查原安装。");
                // Legacy installers did not store a mask. Links.Set still
                // verifies every field of the old installer shortcut.
                object mask = key.GetValue("ShortcutFlags");
                links = mask == null ? Links.Menu | Links.Desktop :
                    mask is int && (int)mask >= 0 && (int)mask <= 3 ? (int)mask : 0;
                return new Payload(lines);
            }
        }

        internal static bool HasDesktop() { return File.Exists(DesktopLink); }

        private static readonly string LocalTemp = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        private const string CopyPrefix = "RELAY-Uninstall-";

        // A running EXE can be renamed on its own volume, but cannot be
        // copied and deleted across volumes. In that case show the same
        // confirmation wizard from a verified temporary copy first.
        internal static bool StartRemovalCopy()
        {
            var old = Installed();
            if (old.Lines.Length == 0) return false;
            string current = CheckUninstaller(old);
            if (current == null || Same(Path.GetPathRoot(current), Path.GetPathRoot(LocalTemp))) return false;
            Directory.CreateDirectory(LocalTemp);
            string copy = Path.Combine(LocalTemp, CopyPrefix + Guid.NewGuid().ToString("N") + ".exe");
            File.Copy(current, copy, false);
            try
            {
                if (Payload.Digest(copy) != old.Hash["Uninstall.exe"]) throw new IOException("卸载程序副本校验失败。");
                using (Process.Start(new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = LocalTemp })) { }
                return true;
            }
            catch { File.Delete(copy); throw; }
        }

        private static string CheckUninstaller(Payload old)
        {
            InstallPath.Available(Folder);
            string original = Path.Combine(Folder, "Uninstall.exe");
            string running = Assembly.GetExecutingAssembly().Location;
            Deployment.Guard(original);
            if (Payload.Digest(original) != old.Hash["Uninstall.exe"])
                throw new IOException("卸载程序已更改，未移除任何文件。");
            if (Same(original, running)) return running;
            string file = Path.GetFileNameWithoutExtension(running);
            Guid id;
            if (!Same(Path.GetDirectoryName(running), LocalTemp) || !file.StartsWith(CopyPrefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(file.Substring(CopyPrefix.Length), "N", out id) ||
                Payload.Digest(running) != old.Hash["Uninstall.exe"])
                throw new IOException("请从 Windows 的已安装应用打开卸载程序。");
            return null; // No executable in the installation folder is running.
        }

        private static void EnsureClosed()
        {
            EventWaitHandle running;
            if (EventWaitHandle.TryOpenExisting(@"Local\Relay_PerfMonitor_496b74a2", out running))
            {
                running.Dispose();
                throw new InvalidOperationException("RELAY 正在运行。请右击任务栏托盘中的 RELAY 图标，选择“退出 RELAY”后重试。");
            }
        }

        private static void Register(Deployment tx, string folder, Payload package, int links = 0)
        {
            var saved = new Dictionary<string, KeyValuePair<RegistryValueKind, object>>();
            bool exists;
            using (var original = Registry.CurrentUser.OpenSubKey(Entry))
            {
                exists = original != null;
                if (exists)
                    foreach (var key in original.GetValueNames())
                        saved.Add(key, new KeyValuePair<RegistryValueKind, object>(original.GetValueKind(key),
                            original.GetValue(key, null, RegistryValueOptions.DoNotExpandEnvironmentNames)));
            }
            tx.RollBackWith(delegate
            {
                Registry.CurrentUser.DeleteSubKey(Entry, false);
                if (exists)
                    using (var backup = Registry.CurrentUser.CreateSubKey(Entry))
                        foreach (var pair in saved) backup.SetValue(pair.Key, pair.Value.Value, pair.Value.Key);
            });
            if (package == null) { Registry.CurrentUser.DeleteSubKey(Entry, false); return; }
            using (var key = Registry.CurrentUser.CreateSubKey(Entry))
            {
                key.SetValue("DisplayName", "RELAY 界标 · 系统性能监视器");
                key.SetValue("DisplayVersion", Version);
                key.SetValue("DisplayIcon", Path.Combine(folder, "Relay.exe") + ",0");
                key.SetValue("Publisher", "RELAY");
                key.SetValue("InstallLocation", folder);
                key.SetValue("UninstallString", "\"" + Path.Combine(folder, "Uninstall.exe") + "\"");
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture));
                key.SetValue("EstimatedSize", (int)((package.Size + 1023) / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("Payload", package.Lines, RegistryValueKind.MultiString);
                key.SetValue("ShortcutFlags", links, RegistryValueKind.DWord);
            }
        }

        private static void UpdateAutostart(Deployment tx, string nextApp)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Startup, true))
            {
                if (key == null) return;
                string value = key.GetValue("RelayMonitor", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                if (!Same(value, "\"" + App + "\" --tray")) return;
                var kind = key.GetValueKind("RelayMonitor");
                if (nextApp == null) key.DeleteValue("RelayMonitor", false);
                else key.SetValue("RelayMonitor", "\"" + nextApp + "\" --tray", kind);
                tx.RollBackWith(delegate
                {
                    using (var write = Registry.CurrentUser.CreateSubKey(Startup)) write.SetValue("RelayMonitor", value, kind);
                });
            }
        }

        internal static bool Run(bool remove, bool shortcut, string destination)
        {
            EnsureClosed();
            string original = Folder;
            int links;
            Payload old = Installed(out links);
            if (!Same(original, Folder)) throw new InvalidOperationException("安装记录已更改，请重新打开安装程序。");
            if (remove && old.Lines.Length == 0) throw new InvalidOperationException("未找到此用户的安装记录。");
            string target = remove ? Folder : InstallPath.Normalize(destination);
            bool moving = old.Lines.Length > 0 && !Same(Folder, target);
            using (var tx = new Deployment(target))
            {
                if (remove)
                {
                    string running = CheckUninstaller(old);
                    Links.Set(tx, DesktopLink, App, false, CustomIcon, (links & Links.Desktop) != 0);
                    Links.Set(tx, MenuLink, App, false, CustomIcon, (links & Links.Menu) != 0);
                    tx.Uninstall(old, running);
                    UpdateAutostart(tx, null);
                    Register(tx, Folder, null);
                }
                else
                {
                    var pkg = Payload.Read(Assembly.GetExecutingAssembly());
                    string app = Path.Combine(target, "Relay.exe");
                    int flags = 0;
                    tx.InstallOrMove(pkg, old, Folder, delegate {
                        string previous = moving ? App : null;
                        if (Links.Set(tx, MenuLink, app, true, CustomIcon, (links & Links.Menu) != 0, previous))
                            flags |= Links.Menu;
                        if (Links.Set(tx, DesktopLink, app, shortcut, CustomIcon, (links & Links.Desktop) != 0, previous))
                            flags |= Links.Desktop;
                    });
                    if (moving) UpdateAutostart(tx, app);
                    Register(tx, target, pkg, flags);
                }
                tx.Commit();
                if (remove) Deployment.TryRemoveEmpty(target);
                else Folder = target;
                return tx.Preserved.Count != 0;
            }
        }

        internal static void StartApp()
        {
            using (Process.Start(new ProcessStartInfo(App, "--setup") { UseShellExecute = false, WorkingDirectory = Folder })) { }
        }
    }
}
