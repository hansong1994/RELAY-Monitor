using System;
using System.IO;
using System.Runtime.InteropServices;

namespace RelaySetup
{
    internal static class Links
    {
        internal const int Menu = 1, Desktop = 2;
        internal const string Description = "RELAY 界标 · 系统性能监视器";

        private static bool IsIcon(string location, string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            int comma = location.LastIndexOf(',');
            return comma > 0 && location.Substring(comma + 1).Trim() == "0" &&
                   string.Equals(location.Substring(0, comma).Trim('"'), path, StringComparison.OrdinalIgnoreCase);
        }

        // Never inspect an arbitrary icon path from a shortcut. Only look at
        // our own settings file. A missing or incomplete icon uses the EXE.
        private static bool ValidIcon(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                Deployment.Guard(path);
                using (var reader = new BinaryReader(File.OpenRead(path)))
                {
                    long size = reader.BaseStream.Length;
                    if (size < 22 || size > 4194304 || reader.ReadUInt32() != 65536) return false;
                    int n = reader.ReadUInt16();
                    if (n < 1 || n > 64) return false;
                    for (int i = 0; i < n; i++)
                    {
                        reader.ReadUInt64();
                        long bytes = reader.ReadUInt32(), start = reader.ReadUInt32();
                        if (bytes < 16 || start < 6 + 16 * n || start + bytes > size) return false;
                    }
                    return true;
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // Return true only for a link that this installation owns. Do not
        // adopt user-created links or overwrite a manually chosen icon.
        internal static bool Set(Deployment tx, string path, string app, bool enabled,
                                 string custom = null, bool managed = true, string previousApp = null)
        {
            if (!enabled && (!managed || !File.Exists(path))) return false;
            string directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory)) throw new IOException("系统未提供快捷方式目录。");
            // Validate ownership against the original installation, even when
            // both versions share the same custom icon in the user's profile.
            string original = previousApp ?? app;
            bool moving = !string.Equals(original, app, StringComparison.OrdinalIgnoreCase);
            string icon = enabled && ValidIcon(custom) ? custom : app;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            try
            {
                bool update = false;
                if (File.Exists(path))
                {
                    Deployment.Guard(path);
                    dynamic previous = shell.CreateShortcut(path);
                    try
                    {
                        string target = previous.TargetPath;
                        if (!string.Equals(target, original, StringComparison.OrdinalIgnoreCase))
                        {
                            if (moving && string.Equals(target, app, StringComparison.OrdinalIgnoreCase)) return false;
                            if (enabled) throw new IOException("同名快捷方式指向其他程序，请先将其重命名。\n" + path);
                            return false;
                        }
                        if (!managed || (string)previous.Description != Description ||
                            !string.IsNullOrEmpty((string)previous.Arguments) ||
                            !string.Equals((string)previous.WorkingDirectory, Path.GetDirectoryName(original), StringComparison.OrdinalIgnoreCase))
                            return false;
                        string location = (string)previous.IconLocation ?? "";
                        if (!IsIcon(location, original) && !IsIcon(location, custom)) return false;
                        if (enabled && !moving && IsIcon(location, icon)) return true;
                    }
                    finally { Marshal.FinalReleaseComObject(previous); }
                    if (!enabled) { tx.MoveAside(path); return false; }
                    update = true;
                }
                if (!enabled) return false;
                Directory.CreateDirectory(directory);
                string temp = Deployment.Temp(directory, ".lnk");
                try
                {
                    if (update) File.Copy(path, temp, false);
                    dynamic item = shell.CreateShortcut(temp);
                    try
                    {
                        if (!update || moving)
                        {
                            item.TargetPath = app;
                            item.WorkingDirectory = Path.GetDirectoryName(app);
                            item.Description = Description;
                        }
                        item.IconLocation = icon + ",0";
                        item.Save();
                    }
                    finally { Marshal.FinalReleaseComObject(item); }
                    if (update) tx.MoveAside(path);
                    tx.Put(temp, path);
                    return true;
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }
    }
}
