using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Special = System.Environment.SpecialFolder;

namespace Relay
{
    internal static class TerminalUsage
    {
        const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
        const string Policies = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
        const string StartPolicy = @"Software\Policies\Microsoft\Windows\Explorer";
        const string Assist = Explorer + @"\UserAssist\";
        const string Apps = Assist + @"{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";
        const string Links = Assist + @"{F4E57C4B-2036-45F0-A9AB-443BCFE33D9F}\Count";

        static int Setting(RegistryKey root, string path, string key, int fallback = 0)
        {
            using (var k = root.OpenSubKey(path, false))
                return k == null ? fallback : Convert.ToInt32(k.GetValue(key, fallback, RegistryValueOptions.DoNotExpandEnvironmentNames));
        }

        internal static bool TrackingAllowed
        {
            get
            {
                try
                {
                    if (Setting(Registry.CurrentUser, Explorer + @"\Advanced", "Start_TrackProgs", 1) != 1 ||
                        Setting(Registry.CurrentUser, Assist + "Settings", "NoLog") != 0) return false;
                    foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                        if (Setting(root, Policies, "NoInstrumentation") != 0 ||
                            Setting(root, Policies, "NoStartMenuMFUprogramsList") != 0 ||
                            Setting(root, StartPolicy, "ShowOrHideMostUsedApps") == 2) return false;
                    return true;
                }
                catch (Exception) { return false; }
            }
        }

        // UserAssist stores either the literal path or a known-folder alias.
        // Resolve the aliases from system settings only, without touching folders.
        static Dictionary<string, string> Aliases()
        {
            var result = new Dictionary<string, string>();
            Action<Special,string> add = delegate(Special code, string guid)
            {
                string path = Environment.GetFolderPath(code, Environment.SpecialFolderOption.DoNotVerify);
                if (!string.IsNullOrEmpty(path)) result.Add("{" + guid + "}", path.TrimEnd('\\'));
            };
            add(Special.Programs, "A77F5D77-2E2B-44C3-A6A2-ABA601054A51");
            add(Special.CommonPrograms, "0139D44E-6AFE-49F2-8690-3DAFCAE6FFB8");
            add(Special.StartMenu, "625B53C3-AB48-4EC1-BA1F-A1EF4146FC19");
            add(Special.CommonStartMenu, "A4115719-D62E-491D-AA7C-E74B8BE3B067");
            add(Special.ProgramFiles, "905E63B6-C1BF-494E-B29C-65B732D3D21A");
            add(Special.ProgramFiles, "6D809377-6AF0-444B-8957-A3773F02200E");
            add(Special.ProgramFilesX86, "7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E");
            add(Special.CommonApplicationData, "62AB5D82-FDC1-4DC3-A9DD-070D1D495D97");
            add(Special.LocalApplicationData, "F1B32785-6FBA-4FCF-9D55-7B8E7F157091");
            add(Special.ApplicationData, "3EB685DB-65F9-4CF6-A03A-E3EF65729F3D");
            add(Special.UserProfile, "5E6C858F-0E22-4760-9AFE-EA3317B67173");
            add(Special.System, "1AC14E77-02E7-4E5D-B744-2EB1AE5198B7");
            add(Special.SystemX86, "D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27");
            add(Special.Windows, "F38BF404-1D43-42F2-9305-67DE0B28FC23");
            return result;
        }

        static string Rotate(string value)
        {
            var text = value.ToCharArray();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 'A' && c <= 'Z') text[i] = (char)('A' + (c - 'A' + 13) % 26);
                if (c >= 'a' && c <= 'z') text[i] = (char)('a' + (c - 'a' + 13) % 26);
            }
            return new string(text);
        }

        static bool Eligible(StartApp app)
        {
            if (app == null || string.IsNullOrWhiteSpace(app.Id) || string.IsNullOrWhiteSpace(app.Name)) return false;
            string target = app.TargetPath ?? "";
            if (target.Length > 0 && !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                !target.EndsWith(".msc", StringComparison.OrdinalIgnoreCase) &&
                !target.EndsWith(".cpl", StringComparison.OrdinalIgnoreCase) &&
                !target.EndsWith(".com", StringComparison.OrdinalIgnoreCase)) return false;
            const RegexOptions match = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            if (Regex.IsMatch(app.Name, @"卸载|安装(程序|包|向导|工具)|帮助文档|用户(指南|手册)|使用说明|发行说明|检查更新|^安装|^(帮助|文档)$|\b(uninstall(er)?|setup|installer|readme|read me|release notes|user manual|documentation|uninstalling)\b", match)) return false;
            return !Regex.IsMatch(Path.GetFileNameWithoutExtension(target),
                @"^(unins(tall(er)?)?\d*|unwise|msiexec|install(er)?|setup\d*|hh|rundll32|wscript|cscript|mshta)$", match);
        }

        // A path shared by several launchers is ambiguous. Only use their
        // individual application IDs or exact menu links, never the base name.
        static void Claim(Dictionary<string, string> owners, string key, string id)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 16383) return;
            string previous;
            if (!owners.TryGetValue(key, out previous)) owners.Add(key, id);
            else if (previous != id) owners[key] = null;
        }

        static void ClaimPath(Dictionary<string, string> owners, Dictionary<string,string> aliases, string path, string id)
        {
            if (string.IsNullOrEmpty(path)) return;
            Claim(owners, path, id);
            foreach (var alias in aliases)
                if (path.Length > alias.Value.Length && path[alias.Value.Length] == '\\' &&
                    path.StartsWith(alias.Value, StringComparison.OrdinalIgnoreCase))
                    Claim(owners, alias.Key + path.Substring(alias.Value.Length), id);
        }

        // Query only values generated from this menu's validated application
        // catalog. Never enumerate registry values or read document history.
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegQueryValueExW(SafeRegistryHandle key, string name, IntPtr reserved,
                                           out uint type, [Out] byte[] data, ref uint length);

        static void ReadCounts(string path, Dictionary<string,string> owners, bool plain, Dictionary<string,int> counts)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(path, false))
            {
                if (key == null) return;
                // Ignore unknown record versions. Consume only the launch
                // counter, never focus duration or last-used timestamps.
                var data = new byte[72];
                foreach (var query in owners)
                {
                    if (query.Value == null) continue;
                    uint length = (uint)data.Length, type;
                    string name = plain ? query.Key : Rotate(query.Key);
                    if (RegQueryValueExW(key.Handle, name, IntPtr.Zero, out type, data, ref length) != 0 ||
                        type != 3 || length != data.Length) continue;
                    int n = BitConverter.ToInt32(data, 4), previous;
                    counts.TryGetValue(query.Value, out previous);
                    if (n > previous) counts[query.Value] = n;
                }
                Array.Clear(data, 0, data.Length);
            }
        }

        static Dictionary<string,int> WindowsCounts(List<StartApp> apps)
        {
            var counts = new Dictionary<string,int>();
            try
            {
                var aliases = Aliases();
                var targets = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                var shortcuts = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach (var app in apps)
                {
                    Claim(targets, app.ModelId, app.Id);
                    ClaimPath(targets, aliases, app.TargetPath, app.Id);
                    foreach (var link in app.MenuLinks) ClaimPath(shortcuts, aliases, link, app.Id);
                }
                bool plain = Setting(Registry.CurrentUser, Assist + "Settings", "NoEncrypt") != 0;
                ReadCounts(Apps, targets, plain, counts);
                ReadCounts(Links, shortcuts, plain, counts);
            }
            catch (Exception) { /* Shell counters are optional. */ }
            return counts;
        }

        static int Count(Dictionary<string,int> usage, string id)
        {
            int value;
            return usage != null && usage.TryGetValue(id, out value) && value > 0 ? value : 0;
        }

        internal static List<string> Rank(List<StartApp> apps, Dictionary<string,int> local)
        {
            var ranking = new List<string>();
            if (apps == null || apps.Count == 0 || !TrackingAllowed) return ranking;
            var available = apps.Where(Eligible).ToList();
            var native = WindowsCounts(available);
            // Windows can observe the same launch as RELAY. Do not count it twice.
            var sorted = available.OrderByDescending(a => Math.Max(Count(native, a.Id), Count(local, a.Id)))
                                  .ThenByDescending(a => Count(native, a.Id));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var app in sorted)
            {
                if (Count(native, app.Id) == 0 && Count(local, app.Id) == 0) break;
                string title = app.Name.Trim().Normalize(NormalizationForm.FormKC);
                if (seen.Contains(title) || seen.Contains(app.Id) ||
                    (!string.IsNullOrEmpty(app.TargetPath) && seen.Contains(app.TargetPath)) ||
                    (!string.IsNullOrEmpty(app.ModelId) && seen.Contains(app.ModelId))) continue;
                ranking.Add(app.Id);
                seen.Add(title);
                seen.Add(app.Id);
                if (!string.IsNullOrEmpty(app.TargetPath)) seen.Add(app.TargetPath);
                if (!string.IsNullOrEmpty(app.ModelId)) seen.Add(app.ModelId);
            }
            return ranking;
        }
    }
}
