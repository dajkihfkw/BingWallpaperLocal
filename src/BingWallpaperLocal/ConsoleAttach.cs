using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace BingWallpaperLocal
{
    /// <summary>
    /// The exe is a Windows GUI subsystem binary, so it has no console of its own.
    /// When it is started from a terminal (cmd.exe), we attach to that console so --selftest
    /// and --help output is visible. This never creates a new window.
    /// </summary>
    internal static class ConsoleAttach
    {
        private const int ATTACH_PARENT_PROCESS = -1;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AllocConsole();

        private static bool _initialized;

        public static void AttachToParent(bool allocateIfMissing)
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                if (!AttachConsole(ATTACH_PARENT_PROCESS) && allocateIfMissing)
                    AllocConsole();

                // Rebind Console.Out to the freshly attached handle.
                var stdout = Console.OpenStandardOutput();
                var writer = new StreamWriter(stdout) { AutoFlush = true };
                Console.SetOut(writer);
            }
            catch
            {
                // If this fails there is simply no console; output still goes to the log file.
            }
        }

        public static void WriteLine(string text)
        {
            try
            {
                Console.Out.WriteLine(text);
            }
            catch
            {
                // ignore
            }
        }

        public static void WriteLineToFile(string path, string text)
        {
            try
            {
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch
            {
                // ignore
            }
        }
    }
}
