using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RelaySetup
{
    // Never invoke the installer entry point or Shell.Run. Exercise only the same
    // deployment transaction used by setup, under a newly created test directory.
    internal static class Verify
    {
        private static void Require(bool condition, string what)
        {
            if (!condition) throw new InvalidDataException(what);
        }

        private static IEnumerable<T> Controls<T>(DependencyObject root) where T : FrameworkElement
        {
            if (root is T) yield return (T)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var item in Controls<T>(VisualTreeHelper.GetChild(root, i))) yield return item;
        }

        private static void Preview(Assembly assembly, string folder, bool remove, bool update, bool source)
        {
            Type wizard = assembly.GetType("RelaySetup.Wizard", true);
            string location = Path.Combine(Path.GetPathRoot(folder), @"Users\Example\AppData\Local\Programs\RelayMonitor");
            object[] options = { remove, update, true, source, location };
            var ui = (Window)Activator.CreateInstance(wizard, BindingFlags.NonPublic | BindingFlags.Instance, null, options, null);
            for (int step = 0; step < 2; step++)
            {
                if (step != 0) wizard.GetMethod("Draw", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(ui, new object[] { true, false });
                var content = (Viewbox)ui.Content;
                var layout = (FrameworkElement)content.Child;
                var size = new Size(layout.Width, layout.Height);
                content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                Require(!ui.IsVisible, "Installer preview opened a window.");
                var path = Controls<TextBox>(content).SingleOrDefault(t => AutomationProperties.GetName(t) == "安装路径");
                if (!remove && step == 0)
                {
                    var buttons = Controls<Button>(content).ToArray();
                    var reset = buttons.Single(b => AutomationProperties.GetName(b) == (update ? "恢复原路径" : "恢复默认路径"));
                    Require(path != null && path.Text == location && !path.IsReadOnly && path.ActualWidth > 0 &&
                        buttons.Any(b => AutomationProperties.GetName(b) == "浏览文件夹" && b.IsEnabled) &&
                        Controls<TextBlock>(content).Any(e => AutomationProperties.GetAutomationId(e) == "目标盘空间" &&
                            e.Text.Contains("预计需要") && e.Text.Contains("MB")),
                        "Installer path selection is incomplete.");
                    path.Text = @"D:\应用\RelayMonitor";
                    if (update) Require(buttons.Any(b => Equals(b.Content, "迁移并更新")), "No relocation notice.");
                    content.UpdateLayout();
                    if (update) SavePreview(content, size, folder, "Move.png");
                    reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Require(path.Text == location && (!update || buttons.Any(b => Equals(b.Content, "更新安装"))),
                        "Reset did not restore the initial location and action.");
                    content.UpdateLayout();
                }
                else Require(path == null || path.IsReadOnly, "Unexpected editable installation path.");
                string name = (remove ? "Uninstall" : update ? "Upgrade" : "Setup") + step + ".png";
                SavePreview(content, size, folder, name);
            }
        }

        private static void SavePreview(Visual content, Size size, string folder, string name)
        {
            var bmp = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = File.Create(Path.Combine(folder, name))) encoder.Save(stream);
        }

        private static void CheckFiles(string root, Payload package)
        {
            foreach (var pair in package.Hash)
                Require(Payload.Digest(Path.Combine(root, pair.Key)) == pair.Value, "Hash mismatch for " + pair.Key);
        }

        private static void CheckIcons(string folder, string root, string shortcut, string app)
        {
            string custom = Path.Combine(folder, "AppIcon.ico");
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(16, 16, 96, 96,
                PixelFormats.Bgra32, null, Enumerable.Repeat(unchecked((int)0xffffe338), 256).ToArray(), 64)));
            using (var file = new BinaryWriter(File.Create(custom)))
            {
                file.Write(new byte[] { 0, 0, 1, 0, 1, 0, 16, 16, 0, 0, 1, 0, 32, 0 });
                file.Write(0); file.Write(22);
                png.Save(file.BaseStream);
                file.BaseStream.Position = 14;
                file.Write((int)file.BaseStream.Length - 22);
            }
            string original = Payload.Digest(shortcut);
            using (var tx = new Deployment(root))
            {
                Require(!Links.Set(tx, shortcut, app, true, custom, false) && Payload.Digest(shortcut) == original,
                    "A pre-existing personal shortcut was adopted.");
                Require(Links.Set(tx, shortcut, app, true, custom, true) && Payload.Digest(shortcut) != original,
                    "Upgrade did not apply the profile icon.");
            }
            Require(Payload.Digest(shortcut) == original, "Shortcut update rollback failed.");
            using (var tx = new Deployment(root))
            {
                Links.Set(tx, shortcut, app, true, custom, true);
                string changed = Payload.Digest(shortcut);
                Require(Links.Set(tx, shortcut, app, true, custom, true) && changed == Payload.Digest(shortcut),
                    "Upgrade failed to preserve an active custom icon.");
                Links.Set(tx, shortcut, app, false, custom, true);
                Require(!File.Exists(shortcut) && File.Exists(custom), "Incorrect uninstall with a custom icon.");
            }
            Require(Payload.Digest(shortcut) == original, "Custom shortcut uninstall rollback failed.");
            Console.WriteLine("PASS   shortcut ownership, custom icon upgrade, uninstall and rollback");
        }

        private static void CheckPaths(string folder)
        {
            string parent = Path.Combine(folder, "应用 程序");
            string path = Path.Combine(parent, "RelayMonitor");
            Require(InstallPath.ForParent(parent) == path && InstallPath.ForParent(path) == path &&
                InstallPath.ForParent(Path.GetPathRoot(folder)) == Path.Combine(Path.GetPathRoot(folder), "RelayMonitor") &&
                InstallPath.Normalize(path + "\\") == path && InstallPath.Normalize(parent) == parent,
                "Directory picker or manual path normalization failed.");
            foreach (string invalid in new[] {
                "", @"relative\RELAY", Path.GetPathRoot(folder), @"\\localhost\Share\RELAY",
                Path.Combine(parent, @"..\Other"), Path.Combine(parent, "CON.txt"),
                Path.Combine(parent, "app:stream"), Path.Combine(parent, "bad*name"),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RelayMonitor")
            })
            {
                bool rejected = false;
                try { InstallPath.Normalize(invalid); }
                catch (IOException) { rejected = true; }
                Require(rejected, "Unsafe location was accepted: " + invalid);
            }
            InstallPath.CheckTarget(path, 0, false);
            bool lowSpace = false;
            try { InstallPath.CheckTarget(path, long.MaxValue, false); }
            catch (IOException) { lowSpace = true; }
            Require(lowSpace, "Destination with insufficient free space was accepted.");
            Require(!Directory.Exists(parent), "Input validation created a directory.");
            Console.WriteLine("PASS   manual and browsed paths, Unicode, spaces, invalid destinations and disk space");
        }

        private static void CheckLink(string path, string app, string icon)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            try
            {
                dynamic item = shell.CreateShortcut(path);
                try
                {
                    string location = item.IconLocation;
                    int comma = location.LastIndexOf(',');
                    Require(string.Equals((string)item.TargetPath, app, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals((string)item.WorkingDirectory, Path.GetDirectoryName(app), StringComparison.OrdinalIgnoreCase) &&
                        comma > 0 && string.Equals(location.Substring(0, comma).Trim('"'), icon, StringComparison.OrdinalIgnoreCase) &&
                        location.Substring(comma + 1).Trim() == "0", "Incorrect relocated shortcut " + path);
                }
                finally { Marshal.FinalReleaseComObject(item); }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        private static void CheckMove(string folder, Payload pkg)
        {
            string before = Path.Combine(folder, "Old");
            string after = InstallPath.ForParent(Path.Combine(folder, "应用 程序"));
            string oldApp = Path.Combine(before, "Relay.exe"), app = Path.Combine(after, "Relay.exe");
            string original = Path.Combine(before, "README.md"), personal = Path.Combine(before, "personal.txt");
            string custom = Path.Combine(folder, "AppIcon.ico");
            string menu = Path.Combine(folder, "菜单.lnk"), desktop = Path.Combine(folder, "桌面.lnk");
            using (var tx = new Deployment(before))
            {
                tx.InstallOrMove(pkg, new Payload(null), before);
                Links.Set(tx, menu, oldApp, true);
                Links.Set(tx, desktop, oldApp, true, custom);
                tx.Commit();
            }
            string menuHash = Payload.Digest(menu), desktopHash = Payload.Digest(desktop);
            File.WriteAllText(original, "edited");
            File.WriteAllText(personal, "mine");
            Directory.CreateDirectory(after);
            string conflict = Path.Combine(after, "LICENSE.md"), other = Path.Combine(after, "other.txt");
            File.WriteAllText(other, "unrelated");
            bool blocked = false;
            try { InstallPath.CheckTarget(after, pkg.Size, false); }
            catch (IOException) { blocked = true; }
            Require(blocked && File.ReadAllText(other) == "unrelated" && Directory.GetFiles(after).Length == 1,
                "Destination check accepted or changed a non-empty directory.");
            InstallPath.CheckTarget(before, pkg.Size, true);
            File.Delete(other);
            File.WriteAllText(conflict, "foreign");
            blocked = false;
            try { using (var tx = new Deployment(after)) tx.InstallOrMove(pkg, pkg, before); }
            catch (IOException) { blocked = true; }
            Require(blocked && File.ReadAllText(conflict) == "foreign" && Directory.GetFiles(after).Length == 1 &&
                Payload.Digest(oldApp) == pkg.Hash["Relay.exe"], "Relocation overwrote a foreign destination file.");
            File.Delete(conflict);
            string nested = Path.Combine(before, "nested");
            blocked = false;
            try { using (var tx = new Deployment(nested)) tx.InstallOrMove(pkg, pkg, before); }
            catch (IOException) { blocked = true; }
            Require(blocked && !Directory.Exists(nested), "Nested relocation was accepted.");
            foreach (bool commit in new[] { false, true })
            {
                using (var tx = new Deployment(after))
                {
                    tx.InstallOrMove(pkg, pkg, before, delegate
                    {
                        CheckFiles(after, pkg);
                        Require(File.Exists(oldApp), "Old application removed before retargeting links.");
                        Require(!Links.Set(tx, menu, app, true, null, false, oldApp) && Payload.Digest(menu) == menuHash,
                            "Relocation took ownership of a personal link.");
                        Require(Links.Set(tx, menu, app, true, null, true, oldApp) &&
                            Links.Set(tx, desktop, app, true, custom, true, oldApp), "Relocation lost a managed link.");
                    });
                    Require(tx.Preserved.Contains("README.md"), "Modified file was not reported.");
                    CheckLink(menu, app, app);
                    CheckLink(desktop, app, custom);
                    if (commit) tx.Commit();
                }
                Require(File.ReadAllText(original) == "edited" && File.ReadAllText(personal) == "mine",
                    "Relocation altered unrelated or edited files.");
                if (!commit)
                {
                    Require((!Directory.Exists(after) || !Directory.EnumerateFileSystemEntries(after).Any()) &&
                        Payload.Digest(menu) == menuHash &&
                        Payload.Digest(desktop) == desktopHash, "Relocation rollback left files or changed shortcuts.");
                    foreach (var file in pkg.Hash.Where(x => x.Key != "README.md"))
                        Require(Payload.Digest(Path.Combine(before, file.Key)) == file.Value, "Rollback lost " + file.Key);
                }
            }
            Require(Directory.GetFiles(before).Length == 2, "Old installation left obsolete files.");
            CheckFiles(after, pkg);
            File.WriteAllText(other, "unrelated");
            using (var tx = new Deployment(after))
            {
                Links.Set(tx, menu, app, false);
                Links.Set(tx, desktop, app, false, custom);
                tx.Uninstall(pkg);
                tx.Commit();
            }
            Require(Directory.GetFiles(after).Single() == other && File.ReadAllText(other) == "unrelated" &&
                !File.Exists(menu) && !File.Exists(desktop) &&
                File.Exists(custom), "Custom folder uninstall did not preserve the correct files.");
            Console.WriteLine("PASS   migration, destination conflicts, link retargeting, rollback and custom folder uninstall");
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                var folder = Path.GetFullPath(args[1]);
                var root = Path.Combine(folder, "IsolatedApp");
                Require(!Directory.GetFileSystemEntries(folder).Any(p =>
                    !string.Equals(p, Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase)),
                    "Test directory must be empty apart from the verification tool.");
                var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
                var pkg = Payload.Read(assembly);
                Require(assembly.GetName().Version.ToString() == Relay.PlatformSupport.AssemblyVersion, "Wrong installer version.");
                CheckPaths(folder);
                string personal = Path.Combine(root, "personal.txt");
                string relay = Path.Combine(root, "Relay.exe");
                string readme = Path.Combine(root, "README.md");
                using (var tx = new Deployment(root)) { tx.Install(pkg, new Payload(null)); tx.Commit(); }
                CheckFiles(root, pkg);
                foreach (var file in new[] { relay, Path.Combine(root, "Uninstall.exe") })
                    Require(AssemblyName.GetAssemblyName(file).Version.ToString() == Relay.PlatformSupport.AssemblyVersion,
                        "Mismatched payload version: " + file);
                File.WriteAllLines(Path.Combine(folder, "SHA256.txt"), pkg.Lines);
                foreach (string line in pkg.Lines) Console.WriteLine(line);
                Console.WriteLine("PASS   clean deployment and SHA-256 verification");
                File.WriteAllText(personal, "mine");
                byte[] readmeData = File.ReadAllBytes(readme);
                File.WriteAllText(relay, "simulated previous version");
                var old = new Payload(pkg.Lines.Select(line => line.StartsWith("Relay.exe|", StringComparison.Ordinal)
                    ? "Relay.exe|" + new FileInfo(relay).Length + "|" + Payload.Digest(relay) : line).ToArray());
                File.WriteAllText(readme, "personal notes");
                bool blocked = false;
                try { using (var tx = new Deployment(root)) { tx.Install(pkg, old); tx.Commit(); } }
                catch (IOException) { blocked = true; }
                Require(blocked && File.ReadAllText(readme) == "personal notes" && Payload.Digest(relay) == old.Hash["Relay.exe"],
                    "Conflicting file rollback failed.");
                Console.WriteLine("PASS   modification protection and rollback during upgrade");
                File.WriteAllBytes(readme, readmeData);
                using (var tx = new Deployment(root)) { tx.InstallOrMove(pkg, old, root); tx.Commit(); }
                CheckFiles(root, pkg);
                Require(File.ReadAllText(personal) == "mine", "Personal file changed.");
                Console.WriteLine("PASS   old version replaced, unrelated files preserved");
                string shortcut = Path.Combine(folder, "RELAY 界标.lnk");
                using (var tx = new Deployment(root)) { Links.Set(tx, shortcut, relay, true); tx.Commit(); }
                Require(File.Exists(shortcut), "No shortcut was created.");
                CheckIcons(folder, root, shortcut, relay);
                using (var tx = new Deployment(root))
                {
                    Links.Set(tx, shortcut, relay, true);
                    Links.Set(tx, shortcut, Path.Combine(root, "unrelated.exe"), false);
                    Require(File.Exists(shortcut), "Removed an unrelated shortcut.");
                    Links.Set(tx, shortcut, relay, false);
                    Require(!File.Exists(shortcut), "The managed link was not recognized.");
                }
                Require(File.Exists(shortcut), "Link rollback failed.");
                using (var tx = new Deployment(root)) { Links.Set(tx, shortcut, relay, false); tx.Commit(); }
                Require(!File.Exists(shortcut), "Link removal failed.");
                Console.WriteLine("PASS   sandbox-only .lnk creation, target check, rollback and removal");
                using (var tx = new Deployment(root)) { tx.Uninstall(pkg); }
                CheckFiles(root, pkg);
                Console.WriteLine("PASS   rollback of all staged removals");
                File.WriteAllText(readme, "edited");
                using (var tx = new Deployment(root))
                {
                    tx.Uninstall(pkg);
                    Require(tx.Preserved.Count == 1 && tx.Preserved[0] == "README.md", "Modified README not preserved.");
                    tx.Commit();
                }
                Require(Directory.GetFiles(root).Length == 2 && File.ReadAllText(personal) == "mine" &&
                    File.ReadAllText(readme) == "edited", "Unexpected final state.");
                Console.WriteLine("PASS   uninstall keeps unknown and edited files");
                CheckMove(folder, pkg);
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                bool source = pkg.Hash.ContainsKey("Relay-Source.zip");
                Preview(assembly, folder, false, false, source);
                Preview(assembly, folder, false, true, source);
                Preview(assembly, folder, true, false, source);
                Console.WriteLine("PASS   seven WPF wizard previews, no installation entry point invoked");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
