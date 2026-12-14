using Microsoft.Win32;
using System;
using System.IO;
using System.Security.Principal;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal static class AccountPortrait
    {
        // These values point to the active picture. The profile's roaming
        // AccountPictures directory can contain previous selections.
        const string Pictures = @"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\";
        static readonly int[] Sizes = { 32, 40, 48, 64, 96, 192, 208, 240, 424, 448, 1080 };

        internal static BitmapSource Load(int pixels)
        {
            try
            {
                using (var policy = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer"))
                    if (policy != null && Equals(policy.GetValue("UseDefaultTile"), 1)) return null;

                string sid;
                using (var identity = WindowsIdentity.GetCurrent())
                    sid = identity.User.Value;
                using (var current = Registry.LocalMachine.OpenSubKey(Pictures + sid))
                {
                    if (current == null) return null;
                    int target = Math.Max(1, Math.Min(pixels, Sizes[Sizes.Length - 1]));
                    int start = Array.FindIndex(Sizes, size => size >= target);
                    // Prefer the smallest image that covers the requested size.
                    // If Windows has only smaller copies, try the largest first.
                    for (int n = 0; n < Sizes.Length; n++)
                    {
                        int i = start + n;
                        if (i >= Sizes.Length) i = Sizes.Length - n - 1;
                        var path = current.GetValue("Image" + Sizes[i]) as string;
                        if (String.IsNullOrEmpty(path)) continue;
                        try
                        {
                            if (!IsLocalPortrait(path, sid)) continue;
                            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                                FileShare.ReadWrite | FileShare.Delete))
                            {
                                if (file.Length < 16 || file.Length > 8 * 1024 * 1024) continue;
                                using (var reader = new BinaryReader(file))
                                    return LocalImage.Decode(reader.ReadBytes((int)file.Length), target);
                            }
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                        catch (InvalidDataException) { }
                        catch (ArgumentException) { }
                    }
                }
            }
            catch (Exception) { } // Optional decoration. Caller supplies a generic silhouette.
            return null;
        }

        static bool IsLocalPortrait(string path, string sid)
        {
            if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0)
                return false;
            if (new DriveInfo(path.Substring(0, 3)).DriveType != DriveType.Fixed) return false;
            string full = Path.GetFullPath(path);
            var folder = Path.GetDirectoryName(full);
            if (!String.Equals(Path.GetFileName(folder), sid, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetFileName(Path.GetDirectoryName(folder)), "AccountPictures",
                    StringComparison.OrdinalIgnoreCase)) return false;

            // Walk from the drive down to avoid following junctions or cloud placeholders.
            for (int next = 3; ; next++)
            {
                next = full.IndexOf('\\', next);
                var flags = File.GetAttributes(next < 0 ? full : full.Substring(0, next));
                if ((flags & (FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0) return false;
                if (next < 0) return (flags & FileAttributes.Directory) == 0;
            }
        }
    }
}
