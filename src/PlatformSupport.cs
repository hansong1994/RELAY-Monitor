using System;

namespace Relay
{
    // Both executables declare Windows 10 support in their manifests. Windows 11
    // still reports NT 10.0, so use the build, not the localized product name.
    internal static class PlatformSupport
    {
        internal const string Release = "2.17.0";
        internal const string AssemblyVersion = Release + ".0";
        static readonly int HostBuild = Environment.OSVersion.Version.Build;
#if RELAY_COMPAT_TEST
        internal static int? SimulatedBuild;
        internal static int Build { get { return SimulatedBuild ?? HostBuild; } }
#else
        internal static int Build { get { return HostBuild; } }
#endif
        internal static bool IsWindows10 { get { return Build >= 10240 && Build < 22000; } }
        internal static bool IsWindows11 { get { return Build >= 22000; } }
        // Only block installation if Windows positively reports an older runtime.
        // A missing or unreadable registry value is inconclusive.
        internal static bool FrameworkOutdated
        {
            get
            {
                try
                {
                    object release = Microsoft.Win32.Registry.GetValue(
                        @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release", null);
                    return release is int && (int)release > 0 && (int)release < 528040;
                }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.IO.IOException) { }
                return false;
            }
        }

        internal static string SystemName
        {
            get { return IsWindows11 ? "Windows 11" : IsWindows10 ? "Windows 10" : "Windows"; }
        }
    }
}
