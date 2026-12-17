using System;
using System.IO;

namespace RelaySetup
{
    internal static class InstallPath
    {
        private const string Product = "RelayMonitor";
        private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        internal static readonly string Default = Path.Combine(Local, "Programs", Product);
        private static readonly char[] Invalid = Path.GetInvalidFileNameChars();

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static bool Inside(string path, string parent)
        {
            return !string.IsNullOrEmpty(parent) && (Same(path, parent) ||
                path.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase));
        }

        private static bool Reserved(string part)
        {
            string stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
            return stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                stem == "CONIN$" || stem == "CONOUT$" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                "0123456789¹²³".IndexOf(stem[3]) >= 0);
        }

        // Browsing picks a parent. Typing an absolute path always selects that exact folder.
        internal static string ForParent(string parent)
        {
            if (string.IsNullOrWhiteSpace(parent)) throw new IOException("请选择本地文件夹。");
            string path = parent.Replace('/', '\\').TrimEnd('\\');
            if (!Same(Path.GetFileName(path), Product)) path += "\\" + Product;
            return Normalize(path);
        }

        internal static string Normalize(string value)
        {
            string path = (value ?? "").Replace('/', '\\').TrimEnd('\\');
            if (path.Length < 4 || path[1] != ':' || path[2] != '\\' ||
                "ABCDEFGHIJKLMNOPQRSTUVWXYZ".IndexOf(char.ToUpperInvariant(path[0])) < 0)
                throw new IOException(@"请填写本地磁盘中的完整文件夹路径，例如 D:\应用\RelayMonitor。");
            // Keep room for the transactional .relay-<GUID>.old files on .NET Framework.
            if (path.Length + 44 >= 260) throw new IOException("安装路径过长，请选择层级较少的文件夹。");
            foreach (var part in path.Substring(3).Split('\\'))
                if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOfAny(Invalid) >= 0 || Reserved(part))
                    throw new IOException("文件夹名称无效。请检查路径中的特殊字符、保留名称或末尾的空格。");
            path = Path.GetFullPath(path);
            if (Inside(path, Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ||
                Inside(path, Path.Combine(Local, Product)) || Same(path, Local) ||
                Same(path, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) ||
                Same(path, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)) ||
                Same(path, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) ||
                Same(path, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)))
                throw new IOException("请为 RELAY 选择独立的安装文件夹，避开系统和个人资料目录。");
            return path;
        }

        internal static long Available(string normalized)
        {
            var drive = new DriveInfo(Path.GetPathRoot(normalized));
            if ((drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) || !drive.IsReady)
                throw new IOException("目标盘不可用，请选择已连接的本地磁盘。");
            // Walk from the drive down to avoid following directory junctions.
            string current = drive.RootDirectory.FullName;
            foreach (string part in normalized.Substring(current.Length).Split('\\'))
            {
                current = Path.Combine(current, part);
                FileAttributes attributes;
                try { attributes = File.GetAttributes(current); }
                catch (FileNotFoundException) { break; }
                catch (DirectoryNotFoundException) { break; }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("安装路径包含链接或重定向目录，请选择其他文件夹。\n" + current);
                if ((attributes & FileAttributes.Directory) == 0)
                    throw new IOException("路径中已有同名文件，请选择其他文件夹。\n" + current);
            }
            return drive.AvailableFreeSpace;
        }

        internal static long CheckTarget(string folder, long required, bool existing)
        {
            long available = Available(folder);
            if (available < required)
                throw new IOException("目标盘空间不足。请释放空间或改选其他磁盘。");
            if (!existing && Directory.Exists(folder))
                using (var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator())
                    if (entries.MoveNext())
                        throw new IOException("目标文件夹已有内容。请选择空文件夹，或在路径末尾添加新的子目录。");
            return available;
        }
    }
}
