using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal sealed class StartApp
    {
        internal readonly string Id, Name, Group, Keywords;
        // In-memory only. Never copy these shell identifiers into preferences
        // or search text. A single app can have links in both Programs menus.
        internal readonly string ModelId, TargetPath;
        internal readonly List<string> MenuLinks = new List<string>();
        // An absolute shell item, copied while indexing. No apartment-bound COM
        // object, executable command line, or search string crosses into the UI.
        readonly byte[] item;
        internal StartApp(string id, string name, string group, string keywords, byte[] pidl,
                          string model = null, string target = null)
        {
            Id = id; Name = name; Group = group; Keywords = keywords; item = pidl;
            ModelId = model; TargetPath = target;
        }

        internal BitmapSource LoadIcon(int size)
        {
            ImageFactory factory = null;
            IntPtr bitmap = IntPtr.Zero;
            try
            {
                size = Math.Max(16, Math.Min(256, size));
                Guid iid = typeof(ImageFactory).GUID;
                if (SHCreateItemFromIDList(item, ref iid, out factory) < 0 || factory == null) return null;
                var requested = new Dimensions { Width = size, Height = size };
                // Ask only for the application icon. Never request previews of target files.
                if (factory.GetImage(requested, 4, out bitmap) < 0 || bitmap == IntPtr.Zero) return null;
                var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero,
                    Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            catch (Exception) { return null; }
            finally
            {
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                if (factory != null) Marshal.ReleaseComObject(factory);
            }
        }

        internal void Launch()
        {
            // Use the shell's default verb on this exact indexed item. The
            // shell handles Store activation and shortcut arguments itself.
            IntPtr copy = Marshal.AllocCoTaskMem(item.Length);
            try
            {
                Marshal.Copy(item, 0, copy, item.Length);
                var info = new ExecuteInfo {
                    Size = Marshal.SizeOf(typeof(ExecuteInfo)),
                    Flags = 0x0000000C | 0x00000400 | 0x00004000, // INVOKEIDLIST, NO_UI, UNICODE
                    Show = 1, IdList = copy
                };
                if (!ShellExecuteExW(ref info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeCoTaskMem(copy); }
        }

        [StructLayout(LayoutKind.Sequential)] struct Dimensions { public int Width, Height; }
        [StructLayout(LayoutKind.Sequential)] struct ExecuteInfo
        {
            public int Size, Flags;
            public IntPtr Window, Verb, File, Parameters, Directory;
            public int Show;
            public IntPtr Instance, IdList, Class, ClassKey;
            public uint HotKey;
            public IntPtr IconOrMonitor, Process;
        }
        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ImageFactory { [PreserveSig] int GetImage(Dimensions size, uint flags, out IntPtr bitmap); }
        [DllImport("shell32.dll", ExactSpelling=true)] static extern int SHCreateItemFromIDList(
            [In] byte[] pidl, ref Guid iid, out ImageFactory factory);
        [DllImport("shell32.dll", ExactSpelling=true, SetLastError=true)] static extern bool ShellExecuteExW(ref ExecuteInfo info);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bitmap);
    }

    internal static class StartApps
    {
        static readonly Guid AppsFolder = new Guid("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
        static readonly Guid EnumHandler = new Guid("94F60519-2850-4924-AA5A-D15E84868039");
        static readonly Key Model = new Key("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3", 5);
        static readonly Key Target = new Key("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25", 2);
        static readonly StringComparer Chinese = StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"), true);
        static readonly Encoding Gb = Encoding.GetEncoding(936);
        static readonly int[] Starts = {1601,1637,1833,2078,2274,2302,2433,2594,2787,3106,3212,3472,
                                        3635,3722,3730,3858,4027,4086,4390,4558,4684,4925,5249};
        const string Letters = "ABCDEFGHJKLMNOPQRSTWXYZ";

        // GB2312 level-one characters are ordered by pinyin. Keep the original
        // localized name too, including all characters outside the table.
        static string Initials(string name)
        {
            var result = new StringBuilder();
            foreach (char c in name)
            {
                if (c < 128) { if (char.IsLetterOrDigit(c)) result.Append(c); continue; }
                if (c < 0x4e00 || c > 0x9fff) continue;
                var bytes = Gb.GetBytes(c.ToString());
                if (bytes.Length != 2 || bytes[1] < 161 || bytes[1] > 254) continue;
                int n = (bytes[0] - 160) * 100 + bytes[1] - 160;
                if (n < 1601 || n > 5589) continue;
                int i = Array.BinarySearch(Starts, n);
                result.Append(Letters[i < 0 ? ~i - 1 : i]);
            }
            return result.ToString();
        }

        static string Text(Item item, Key property)
        {
            string value;
            return item.GetString(ref property, out value) == 0 ? value ?? "" : "";
        }

        sealed class Catalog
        {
            readonly Dictionary<string,StartApp> names = new Dictionary<string,StartApp>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<char, bool> fixedDisks = new Dictionary<char, bool>();
            readonly Dictionary<string, StartApp> apps = new Dictionary<string, StartApp>();
            internal List<StartApp> Sorted()
            {
                return apps.Values.OrderBy(a => a.Name, Chinese).ThenBy(a => a.Group, Chinese)
                           .ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
            }

            bool Local(string path)
            {
                if (string.IsNullOrEmpty(path) || path.Length < 3 || path[1] != ':' || path[2] != '\\' ||
                    path.IndexOf(':', 2) >= 0) return false;
                char letter = char.ToUpperInvariant(path[0]);
                if (letter < 'A' || letter > 'Z') return false;
                bool fixedDisk;
                if (!fixedDisks.TryGetValue(letter, out fixedDisk))
                    fixedDisks[letter] = fixedDisk = GetDriveTypeW(letter + ":\\") == 3;
                return fixedDisk;
            }

            static bool Packaged(string model)
            {
                int split = model.IndexOf('!');
                return split > 1 && split < model.Length - 1 && model.LastIndexOf('!') == split &&
                       model.IndexOf('_', 0, split) >= 0 &&
                       model.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '.' || c == '_' || c == '!');
            }

            internal void Add(Item item, string relative, string shortcut = null)
            {
                if (item == null) return;
                string name;
                if (item.GetDisplayName(0, out name) < 0 || string.IsNullOrWhiteSpace(name)) return;
                name = name.Trim();
                if (name.Length > 256 || name.IndexOfAny(new[]{'\\','/','\r','\n','\t'}) >= 0) return;
                if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0,name.Length - 4);
                string model = Text(item, Model);
                bool store = relative == null && Packaged(model);
                string target = store ? "" : Text(item, Target);
                string extra;
                if (store)
                {
                    extra = model.Substring(0, model.IndexOf('_')).Replace('.', ' ');
                }
                else if (Local(target))
                {
                    string extension = Path.GetExtension(target).ToLowerInvariant();
                    if (extension != ".exe" && extension != ".msc" && extension != ".cpl" && extension != ".com") return;
                    extra = Path.GetFileNameWithoutExtension(target);
                }
                else
                {
                    Guid shell;
                    if (relative != null || !target.StartsWith("::{", StringComparison.Ordinal) ||
                        !Guid.TryParse(target.Substring(2), out shell)) return;
                    extra = "";
                }
                string display = name.Normalize(NormalizationForm.FormKC);
                string identity = relative != null ? "menu:" + relative : "apps:" +
                    (model.Length > 0 ? model : target + "|" + display);
                string id;
                using (var sha = SHA256.Create())
                    id = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity.ToUpperInvariant())))
                        .Replace("-", "").ToLowerInvariant();
                string duplicate = display + "|" + (store ? model : target);
                StartApp existing;
                if (names.TryGetValue(duplicate, out existing))
                {
                    if (shortcut != null) existing.MenuLinks.Add(shortcut);
                    return;
                }
                if (apps.ContainsKey(id)) return;
                IntPtr pidl;
                if (SHGetIDListFromObject(item, out pidl) < 0 || pidl == IntPtr.Zero) return;
                try
                {
                    uint length = ILGetSize(pidl);
                    if (length < 3 || length > 65536) return;
                    var copy = new byte[length];
                    Marshal.Copy(pidl, copy, 0, copy.Length);
                    string group = store ? "Microsoft Store" : "桌面应用";
                    string words = display + " " + Initials(display) + " " + extra + (store ? " 商店 " : " ") + group;
                    var entry = new StartApp(id, name, group, words, copy, model, target);
                    if (shortcut != null) entry.MenuLinks.Add(shortcut);
                    apps.Add(id, entry);
                    names.Add(duplicate, entry);
                }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }

            internal void Registered()
            {
                Item folder = null;
                Enumerator list = null;
                try
                {
                    Guid known = AppsFolder, iid = typeof(Item).GUID;
                    if (SHGetKnownFolderItem(ref known, 0, IntPtr.Zero, ref iid, out folder) < 0) return;
                    Guid handler = EnumHandler, enumerator = typeof(Enumerator).GUID;
                    if (folder.BindToHandler(IntPtr.Zero, ref handler, ref enumerator, out list) < 0) return;
                    object next;
                    uint fetched;
                    while (list.Next(1, out next, out fetched) == 0 && next != null)
                    {
                        try { Add(next as Item, null); }
                        catch (Exception) { /* Skip a broken registration. */ }
                        finally { Marshal.ReleaseComObject(next); }
                    }
                }
                finally
                {
                    if (list != null) Marshal.ReleaseComObject(list);
                    if (folder != null) Marshal.ReleaseComObject(folder);
                }
            }

            internal void Menu(Environment.SpecialFolder root, bool descend)
            {
                try
                {
                    string path = Environment.GetFolderPath(root, Environment.SpecialFolderOption.DoNotVerify);
                    if (Local(path)) Scan(path, "", descend ? 10 : 0);
                }
                catch (Exception) { /* The entire menu may be redirected or unavailable. */ }
            }

            void Scan(string directory, string relative, int depth)
            {
                try
                {
                    if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return;
                    foreach (string path in Directory.EnumerateFiles(directory, "*.lnk", SearchOption.TopDirectoryOnly))
                    {
                        Item link = null;
                        try
                        {
                            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                                (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.Offline)) != 0) continue;
                            Guid iid = typeof(Item).GUID;
                            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out link) >= 0)
                                Add(link, relative + Path.GetFileName(path), path);
                        }
                        catch (Exception) { /* Ignore stale shortcuts and access failures. */ }
                        finally { if (link != null) Marshal.ReleaseComObject(link); }
                    }
                    if (depth <= 0) return;
                    foreach (var sub in Directory.EnumerateDirectories(directory))
                    {
                        string name = Path.GetFileName(sub);
                        if (!name.Equals("Startup", StringComparison.OrdinalIgnoreCase))
                            Scan(sub, relative + name + "/", depth - 1);
                    }
                }
                catch (Exception) { /* Keep the accessible part of the index. */ }
            }
        }

        internal static List<StartApp> All()
        {
            var entries = new Catalog();
            try { entries.Registered(); } catch (Exception) { /* Desktop menu fallback below. */ }
            entries.Menu(Environment.SpecialFolder.StartMenu, false);
            entries.Menu(Environment.SpecialFolder.CommonStartMenu, false);
            entries.Menu(Environment.SpecialFolder.Programs, true);
            entries.Menu(Environment.SpecialFolder.CommonPrograms, true);
            return entries.Sorted();
        }

        [StructLayout(LayoutKind.Sequential, Pack=4)]
        struct Key
        {
            public Guid Format;
            public uint Number;
            public Key(string guid, uint number) { Format = new Guid(guid); Number = number; }
        }

        [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Item
        {
            [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out Enumerator result);
            void GetParent();
            [PreserveSig] int GetDisplayName(uint format, [MarshalAs(UnmanagedType.LPWStr)] out string name);
            void GetAttributes(); void Compare();
            void GetPropertyStore(); void GetPropertyStoreWithCreateObject(); void GetPropertyStoreForKeys();
            void GetPropertyDescriptionList(); void Update(); void GetProperty(); void GetCLSID(); void GetFileTime(); void GetInt32();
            [PreserveSig] int GetString(ref Key key, [MarshalAs(UnmanagedType.LPWStr)] out string value);
        }
        [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Enumerator
        {
            [PreserveSig] int Next(uint count, [MarshalAs(UnmanagedType.IUnknown)] out object item, out uint fetched);
        }
        [DllImport("shell32.dll", ExactSpelling=true)] static extern int SHGetKnownFolderItem(
            ref Guid folder, uint flags, IntPtr token, ref Guid iid, out Item result);
        [DllImport("shell32.dll", ExactSpelling=true, CharSet=CharSet.Unicode)] static extern int SHCreateItemFromParsingName(
            string path, IntPtr context, ref Guid iid, out Item result);
        [DllImport("shell32.dll", ExactSpelling=true)] static extern int SHGetIDListFromObject(
            [MarshalAs(UnmanagedType.IUnknown)] object item, out IntPtr pidl);
        [DllImport("shell32.dll", ExactSpelling=true)] static extern uint ILGetSize(IntPtr pidl);
        [DllImport("kernel32.dll", ExactSpelling=true, CharSet=CharSet.Unicode)] static extern uint GetDriveTypeW(string root);
    }
}
