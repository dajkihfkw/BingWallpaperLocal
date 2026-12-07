using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace BingWallpaperLocal
{
    internal enum LogLevel
    {
        Info,
        Warn,
        Error
    }

    /// <summary>
    /// Append-only file logger writing to %LOCALAPPDATA%\BingWallpaperLocal\update.log.
    /// Never throws: logging must not break the wallpaper update.
    /// </summary>
    internal sealed class Logger
    {
        private readonly object _gate = new object();
        private readonly string _path;

        public Logger(string path)
        {
            _path = path;
        }

        public string Path => _path;

        public void Info(string message) => Write(LogLevel.Info, message, null);
        public void Warn(string message) => Write(LogLevel.Warn, message, null);
        public void Error(string message) => Write(LogLevel.Error, message, null);
        public void Error(string message, Exception ex) => Write(LogLevel.Error, message, ex);

        private void Write(LogLevel level, string message, Exception ex)
        {
            try
            {
                string line = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}",
                    DateTime.Now,
                    level.ToString().ToUpperInvariant(),
                    message);

                if (ex != null)
                    line += Environment.NewLine + "    " + ex.GetType().Name + ": " + ex.Message;

                lock (_gate)
                {
                    string dir = System.IO.Path.GetDirectoryName(_path);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    File.AppendAllText(_path, line + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch
            {
                // Logging must never throw.
            }
        }

        public string ReadTail(int maxLines)
        {
            try
            {
                if (!File.Exists(_path)) return "(日志文件尚不存在: " + _path + ")";

                string[] all = File.ReadAllLines(_path, Encoding.UTF8);
                int from = Math.Max(0, all.Length - maxLines);
                var sb = new StringBuilder();
                for (int i = from; i < all.Length; i++)
                {
                    sb.AppendLine(all[i]);
                }
                return sb.ToString();
            }
            catch (Exception ex)
            {
                return "(读取日志失败: " + ex.Message + ")";
            }
        }
    }
}
