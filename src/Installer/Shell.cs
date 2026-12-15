using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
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
        internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "RelayMonitor");
        internal static readonly string App = Path.Combine(Folder, "Relay.exe");
        private static readonly string Uninstaller = Path.Combine(Folder, "Uninstall.exe");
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
                if (key == null) return new Payload(null);
                if (!Same((string)key.GetValue("InstallLocation"), Folder) || key.SubKeyCount != 0)
                    throw new InvalidDataException("安装记录与当前用户目录不一致，未修改任何文件。");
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

        private static void EnsureClosed()
        {
            EventWaitHandle running;
            if (EventWaitHandle.TryOpenExisting(@"Local\Relay_PerfMonitor_496b74a2", out running))
            {
                running.Dispose();
                throw new InvalidOperationException("RELAY 正在运行。请右击任务栏托盘中的 RELAY 图标，选择“退出 RELAY”后重试。");
            }
        }

        private static void Register(Deployment tx, Payload package, int links = 0)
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
                key.SetValue("DisplayIcon", App + ",0");
                key.SetValue("Publisher", "RELAY");
                key.SetValue("InstallLocation", Folder);
                key.SetValue("UninstallString", "\"" + Uninstaller + "\"");
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture));
                key.SetValue("EstimatedSize", (int)((package.Size + 1023) / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("Payload", package.Lines, RegistryValueKind.MultiString);
                key.SetValue("ShortcutFlags", links, RegistryValueKind.DWord);
            }
        }

        private static void RemoveAutostart(Deployment tx)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Startup))
            {
                if (key == null) return;
                string value = key.GetValue("RelayMonitor") as string;
                if (!Same(value, "\"" + App + "\" --tray")) return;
                using (var write = Registry.CurrentUser.OpenSubKey(Startup, true)) write.DeleteValue("RelayMonitor", false);
                tx.RollBackWith(delegate
                {
                    using (var write = Registry.CurrentUser.CreateSubKey(Startup)) write.SetValue("RelayMonitor", value);
                });
            }
        }

        internal static bool Run(bool remove, bool shortcut)
        {
            EnsureClosed();
            int links;
            Payload old = Installed(out links);
            if (remove && old.Lines.Length == 0) throw new InvalidOperationException("未找到此用户的安装记录。");
            using (var tx = new Deployment(Folder))
            {
                if (remove)
                {
                    Links.Set(tx, DesktopLink, App, false, CustomIcon, (links & Links.Desktop) != 0);
                    Links.Set(tx, MenuLink, App, false, CustomIcon, (links & Links.Menu) != 0);
                    tx.Uninstall(old, Assembly.GetExecutingAssembly().Location);
                    RemoveAutostart(tx);
                    Register(tx, null);
                }
                else
                {
                    var pkg = Payload.Read(Assembly.GetExecutingAssembly());
                    tx.Install(pkg, old);
                    bool menu = Links.Set(tx, MenuLink, App, true, CustomIcon, (links & Links.Menu) != 0);
                    bool desktop = Links.Set(tx, DesktopLink, App, shortcut, CustomIcon, (links & Links.Desktop) != 0);
                    Register(tx, pkg, (menu ? Links.Menu : 0) | (desktop ? Links.Desktop : 0));
                }
                tx.Commit();
                if (remove) Deployment.TryRemoveEmpty(Folder);
                return tx.Preserved.Count != 0;
            }
        }

        internal static void StartApp()
        {
            using (Process.Start(new ProcessStartInfo(App, "--setup") { UseShellExecute = false, WorkingDirectory = Folder })) { }
        }
    }
}
