using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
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

        private static void Preview(Assembly assembly, string folder, bool remove, bool update, bool source)
        {
            Type wizard = assembly.GetType("RelaySetup.Wizard", true);
            object[] options = { remove, update, true, source, @"C:\Users\Example\AppData\Local\Programs\RelayMonitor" };
            var ui = (Window)Activator.CreateInstance(wizard, BindingFlags.NonPublic | BindingFlags.Instance, null, options, null);
            for (int step = 0; step < 2; step++)
            {
                if (step != 0) wizard.GetMethod("Draw", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(ui, new object[] { true, false });
                var content = (FrameworkElement)ui.Content;
                var size = new Size(548, 377);
                content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                var bmp = new RenderTargetBitmap(548, 377, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(content);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                string name = (remove ? "Uninstall" : update ? "Upgrade" : "Setup") + step + ".png";
                using (var stream = File.Create(Path.Combine(folder, name))) encoder.Save(stream);
            }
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

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                var folder = Path.GetFullPath(args[1]);
                var root = Path.Combine(folder, "IsolatedApp");
                Require(!Directory.Exists(root), "Test folder already exists.");
                var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
                var pkg = Payload.Read(assembly);
                Require(assembly.GetName().Version.ToString() == Relay.PlatformSupport.AssemblyVersion, "Wrong installer version.");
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
                using (var tx = new Deployment(root)) { tx.Install(pkg, old); tx.Commit(); }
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
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                bool source = pkg.Hash.ContainsKey("Relay-Source.zip");
                Preview(assembly, folder, false, false, source);
                Preview(assembly, folder, false, true, source);
                Preview(assembly, folder, true, false, source);
                Console.WriteLine("PASS   six WPF wizard previews, no installation entry point invoked");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
