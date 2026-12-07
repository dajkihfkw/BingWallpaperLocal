using System;
using System.IO;

namespace BingWallpaperLocal
{
    /// <summary>
    /// Central place for every path the program uses. Everything lives under
    /// %LOCALAPPDATA%\BingWallpaperLocal so a standard user can install without admin rights.
    /// </summary>
    internal static class AppPaths
    {
        public const string AppName = "BingWallpaperLocal";
        public const string TaskName = "BingWallpaperLocal";

        private static string _installDirOverride;

        /// <summary>%LOCALAPPDATA%\BingWallpaperLocal</summary>
        public static string InstallDir
        {
            get
            {
                if (!string.IsNullOrEmpty(_installDirOverride))
                    return _installDirOverride;

                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(localAppData))
                    localAppData = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? ".", "AppData", "Local");

                return Path.Combine(localAppData, AppName);
            }
        }

        /// <summary>Used by --selftest so the self test never touches the real installation.</summary>
        public static void OverrideInstallDir(string dir)
        {
            _installDirOverride = dir;
        }

        public static string InstalledExePath => Path.Combine(InstallDir, AppName + ".exe");
        public static string StateFile => Path.Combine(InstallDir, "state.json");
        public static string LogFile => Path.Combine(InstallDir, "update.log");
        public static string CurrentBmp => Path.Combine(InstallDir, "current.bmp");
        public static string TempDir => Path.Combine(InstallDir, "temp");

        /// <summary>Full path of the currently running executable.</summary>
        public static string CurrentExePath
        {
            get
            {
                try
                {
                    string p = System.Reflection.Assembly.GetEntryAssembly()?.Location;
                    if (!string.IsNullOrEmpty(p)) return p;
                }
                catch
                {
                    // fall through
                }

                try
                {
                    return System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                }
                catch
                {
                    return InstalledExePath;
                }
            }
        }

        public static bool IsRunningFromInstallDir()
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(CurrentExePath).TrimEnd('\\'),
                    Path.GetFullPath(InstalledExePath).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void EnsureInstallDir()
        {
            Directory.CreateDirectory(InstallDir);
            Directory.CreateDirectory(TempDir);
        }
    }
}
