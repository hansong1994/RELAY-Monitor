using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace RelaySetup
{
    // This layer has no shell or registry dependencies. The offline package test uses it directly.
    internal sealed class Payload
    {
        private static readonly string[] Allowed = { "Relay.exe", "README.md", "LICENSE.md", "Uninstall.exe", "Relay-Source.zip" };
        internal readonly Dictionary<string, string> Hash = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly string[] Lines;
        internal readonly Assembly Image;
        internal long Size { get; private set; }

        internal static Payload Read(Assembly image)
        {
            using (Stream file = image.GetManifestResourceStream("Payload.List"))
            using (var reader = new StreamReader(file))
                return new Payload(reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries), image);
        }

        internal Payload(string[] lines, Assembly image = null)
        {
            Image = image;
            Lines = lines ?? new string[0];
            foreach (string line in Lines)
            {
                var part = line.Split('|');
                long length;
                if (part.Length != 3 || !Allowed.Contains(part[0]) || Hash.ContainsKey(part[0]) ||
                    !long.TryParse(part[1], NumberStyles.None, CultureInfo.InvariantCulture, out length) ||
                    length <= 0 || length > int.MaxValue || part[2].Length != 64 || !part[2].All(Uri.IsHexDigit))
                    throw new InvalidDataException("文件清单无效，请重新获取完整安装包。");
                Hash.Add(part[0], part[2].ToUpperInvariant());
                Size += length;
            }
            if ((image != null || Lines.Length > 0) && !Allowed.Take(4).All(Hash.ContainsKey))
                throw new InvalidDataException("文件清单缺少必要的程序文件。");
        }

        internal static string Digest(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }
    }

    internal sealed class Deployment : IDisposable
    {
        private readonly string folder;
        private readonly Stack<Action> undo = new Stack<Action>();
        private readonly List<string> obsolete = new List<string>();
        private string movedFrom;
        private bool committed;
        internal readonly List<string> Preserved = new List<string>();

        internal Deployment(string target)
        {
            folder = Path.GetFullPath(target);
            if (Directory.Exists(folder)) Guard(folder);
        }

        internal static void Guard(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("为保护现有文件，无法处理链接或重定向路径。\n" + path);
        }

        internal void RollBackWith(Action action) { undo.Push(action); }

        internal static string Temp(string directory, string suffix)
        {
            return Path.Combine(directory, ".relay-" + Guid.NewGuid().ToString("N") + suffix);
        }

        // Call only for a known, verified file belonging to this installation.
        internal void MoveAside(string path)
        {
            Guard(path);
            string backup = Temp(Path.GetDirectoryName(path), ".old");
            File.Move(path, backup);
            undo.Push(delegate { File.Move(backup, path); });
            obsolete.Add(backup);
        }

        internal void Put(string temp, string path)
        {
            File.Move(temp, path);
            undo.Push(delegate { File.Delete(path); });
        }

        // Backups stay beside the original files on their own volume. No
        // cross-drive rename is needed and one undo stack covers both sides.
        internal void InstallOrMove(Payload package, Payload previous, string previousFolder, Action updateLinks = null)
        {
            bool existing = previous.Lines.Length > 0;
            bool moving = existing && !string.Equals(folder, previousFolder, StringComparison.OrdinalIgnoreCase);
            InstallPath.CheckTarget(folder, package.Size, existing && !moving);
            if (moving)
            {
                InstallPath.Available(previousFolder);
                if (!Directory.Exists(previousFolder))
                    throw new IOException("找不到原安装目录。请先连接原磁盘，或在原路径修复安装后再迁移。");
                if (folder.StartsWith(previousFolder + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请选择原安装目录之外的文件夹。");
            }
            Install(package, moving ? new Payload(null) : previous);
            if (updateLinks != null) updateLinks();
            if (!moving) return;
            movedFrom = previousFolder;
            foreach (var item in previous.Hash)
                RemoveKnown(movedFrom, item.Key, item.Value);
        }

        internal void Install(Payload package, Payload previous)
        {
            if (package == null || package.Image == null) throw new InvalidDataException();
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
                undo.Push(delegate { TryRemoveEmpty(folder); });
            }
            Guard(folder);
            var staged = new Dictionary<string, string>();
            try
            {
                foreach (var item in package.Hash)
                {
                    string file = Temp(folder, ".new");
                    using (var input = package.Image.GetManifestResourceStream("Payload." + item.Key))
                    using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        staged.Add(item.Key, file);
                        if (input == null) throw new InvalidDataException("安装包内容不完整。");
                        input.CopyTo(stream);
                    }
                    if (Payload.Digest(file) != item.Value)
                        throw new InvalidDataException("安装包文件校验失败，请重新获取。\n" + item.Key);
                }
                foreach (var item in staged)
                {
                    string target = Path.Combine(folder, item.Key);
                    if (File.Exists(target))
                    {
                        Guard(target);
                        string expected;
                        if (!previous.Hash.TryGetValue(item.Key, out expected) || Payload.Digest(target) != expected)
                            throw new IOException("已有同名文件或原文件经过修改。请先将它移到其他位置，再重试。\n" + target);
                        MoveAside(target);
                    }
                    Put(item.Value, target);
                }
                foreach (string old in previous.Hash.Keys)
                    if (!staged.ContainsKey(old)) RemoveKnown(folder, old, previous.Hash[old]);
            }
            finally
            {
                foreach (string temp in staged.Values)
                    if (File.Exists(temp)) File.Delete(temp);
            }
        }

        internal void Uninstall(Payload previous, string runningUninstaller = null)
        {
            foreach (var item in previous.Hash)
            {
                if (item.Key == "Uninstall.exe" && runningUninstaller != null)
                {
                    string path = Path.Combine(folder, item.Key);
                    Guard(path);
                    if (!string.Equals(runningUninstaller, path, StringComparison.OrdinalIgnoreCase) ||
                        Payload.Digest(path) != item.Value)
                        throw new IOException("卸载程序校验失败，请从系统的已安装应用重新打开。");
                    // NTFS allows a running file to be renamed, but holds it open.
                    // Keep only this small, inactive binary in the user's temporary folder.
                    string localTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
                    Directory.CreateDirectory(localTemp);
                    string temp = Temp(localTemp, ".tmp");
                    File.Move(path, temp);
                    undo.Push(delegate { File.Move(temp, path); });
                    continue;
                }
                RemoveKnown(folder, item.Key, item.Value);
            }
        }

        private void RemoveKnown(string directory, string name, string expected)
        {
            string target = Path.Combine(directory, name);
            if (!File.Exists(target)) return;
            Guard(target);
            if (Payload.Digest(target) == expected) MoveAside(target);
            else Preserved.Add(name);
        }

        internal void Commit()
        {
            committed = true;
            foreach (string old in obsolete)
            {
                try { File.Delete(old); }
                catch (IOException) { Preserved.Add(old); }
                catch (UnauthorizedAccessException) { Preserved.Add(old); }
            }
            if (movedFrom != null) TryRemoveEmpty(movedFrom);
        }

        internal static void TryRemoveEmpty(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            if (committed) return;
            bool failed = false;
            while (undo.Count != 0)
            {
                try { undo.Pop()(); }
                catch (Exception) { failed = true; }
            }
            if (failed) throw new IOException("还原时有文件被占用，旧文件已保留为 .old 备份。请检查安装目录。\n" + folder);
        }
    }
}
