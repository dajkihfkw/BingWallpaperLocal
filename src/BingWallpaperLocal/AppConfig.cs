using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BingWallpaperLocal
{
    /// <summary>
    /// Runtime configuration, read once from environment variables.
    /// Every value is validated; invalid values fall back to the default and log a warning.
    /// </summary>
    internal sealed class AppConfig
    {
        public const int MaxIndex = 7;

        private static readonly Regex MarketRegex = new Regex("^[a-z]{2}-[A-Z]{2}$", RegexOptions.CultureInvariant);
        private static readonly Regex ResolutionRegex = new Regex("^[A-Za-z0-9]{3,12}$", RegexOptions.CultureInvariant);

        /// <summary>UHD, 1920x1080, 1366x768, 1920x1200, ...</summary>
        public string Resolution { get; private set; } = "UHD";

        /// <summary>Bing market, e.g. zh-CN / en-US.</summary>
        public string Market { get; private set; } = "en-US";

        /// <summary>1 = English search results, 0 = localized.</summary>
        public int EnSearch { get; private set; }

        /// <summary>Directory mode: when set, every downloaded picture is also saved as yyyy-MM-dd.jpg.</summary>
        public string WallpaperPath { get; private set; }

        /// <summary>
        /// WallpaperDaysAgo (0-7). Used as the starting index when there is no state yet,
        /// and as the default for --index when N is omitted.
        /// </summary>
        public int DaysAgo { get; private set; }

        public static AppConfig Load(Logger log)
        {
            var cfg = new AppConfig();

            cfg.Resolution = ReadResolution(log);
            cfg.Market = ReadMarket(log);
            cfg.EnSearch = ReadEnSearch(log);
            cfg.WallpaperPath = ReadWallpaperPath(log);
            cfg.DaysAgo = ReadDaysAgo(log);

            return cfg;
        }

        private static string ReadResolution(Logger log)
        {
            string raw = Environment.GetEnvironmentVariable("WallpaperResolution");
            if (string.IsNullOrWhiteSpace(raw))
                return "UHD";

            raw = raw.Trim();
            if (IsValidResolution(raw))
                return raw;

            log?.Warn("WallpaperResolution 无效，已忽略: " + raw);
            return "UHD";
        }

        private static string ReadMarket(Logger log)
        {
            string raw = Environment.GetEnvironmentVariable("WallpaperMarket");
            if (string.IsNullOrWhiteSpace(raw))
                return DefaultMarket(log);

            raw = raw.Trim();
            if (IsValidMarket(raw))
                return raw;

            log?.Warn("WallpaperMarket 无效，已忽略: " + raw);
            return DefaultMarket(log);
        }

        private static string DefaultMarket(Logger log)
        {
            try
            {
                string name = CultureInfo.CurrentCulture.Name;
                if (IsValidMarket(name))
                    return name;
            }
            catch
            {
                // ignore
            }

            log?.Info("无法从系统区域推断 market，使用 en-US");
            return "en-US";
        }

        private static int ReadEnSearch(Logger log)
        {
            string raw = Environment.GetEnvironmentVariable("WallpaperEnSearch");
            if (string.IsNullOrWhiteSpace(raw))
                return 0;

            raw = raw.Trim();
            if (raw == "0" || raw == "1")
                return raw == "1" ? 1 : 0;

            log?.Warn("WallpaperEnSearch 无效（只接受 0/1），已忽略: " + raw);
            return 0;
        }

        private static string ReadWallpaperPath(Logger log)
        {
            string raw = Environment.GetEnvironmentVariable("WallpaperPath");
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            raw = raw.Trim();
            if (!IsValidLocalPath(raw))
            {
                log?.Warn("WallpaperPath 必须是不含 UNC 的本地路径，已忽略: " + raw);
                return null;
            }

            return raw;
        }

        private static int ReadDaysAgo(Logger log)
        {
            string raw = Environment.GetEnvironmentVariable("WallpaperDaysAgo");
            if (string.IsNullOrWhiteSpace(raw))
                return 0;

            if (TryParseIndex(raw, out int index))
                return index;

            log?.Warn("WallpaperDaysAgo 无效（应为 0-7），已忽略: " + raw);
            return 0;
        }

        public static bool IsValidResolution(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return ResolutionRegex.IsMatch(value);
        }

        public static bool IsValidMarket(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return MarketRegex.IsMatch(value);
        }

        /// <summary>
        /// Local absolute path only. UNC (\\server\share) and device paths (\\?\...) are rejected.
        /// </summary>
        public static bool IsValidLocalPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (path.StartsWith("\\\\", StringComparison.Ordinal)) return false;   // UNC / device path
            if (path.IndexOfAny(new[] { '<', '>', '"', '|', '?', '*' }) >= 0) return false;

            // Must be rooted and start with a drive letter such as C:\
            if (path.Length < 3) return false;
            if (!char.IsLetter(path[0]) || path[1] != ':') return false;
            if (path[2] != '\\' && path[2] != '/') return false;

            return true;
        }

        /// <summary>Validates the --index / WallpaperDaysAgo style argument.</summary>
        public static bool TryParseIndex(string raw, out int index)
        {
            index = -1;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                return false;

            if (parsed < 0 || parsed > MaxIndex) return false;

            index = parsed;
            return true;
        }

        public override string ToString()
        {
            return "resolution=" + Resolution + ", market=" + Market + ", ensearch=" + EnSearch
                   + ", daysAgo=" + DaysAgo
                   + (WallpaperPath == null ? "" : ", path=" + WallpaperPath);
        }
    }
}
