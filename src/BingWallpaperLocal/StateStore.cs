using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BingWallpaperLocal
{
    /// <summary>Persisted state, stored as state.json next to the exe.</summary>
    internal sealed class AppState
    {
        /// <summary>Local date (yyyy-MM-dd) of the last successful --daily run. Empty when never run.</summary>
        public string LastDailyDate { get; set; } = "";

        /// <summary>Currently displayed picture: 0 = today, 7 = seven days ago.</summary>
        public int Index { get; set; }

        /// <summary>Resolution actually applied (may be 1920x1080 if UHD fell back).</summary>
        public string Resolution { get; set; } = "";

        /// <summary>Bing urlbase of the current picture, e.g. /th?id=OHR.xxx</summary>
        public string Urlbase { get; set; } = "";

        /// <summary>ISO-8601 timestamp of the last successful update.</summary>
        public string UpdatedAt { get; set; } = "";

        /// <summary>Market used for the last update.</summary>
        public string Market { get; set; } = "";

        /// <summary>SHA-256 of the downloaded JPEG.</summary>
        public string Sha256 { get; set; } = "";
    }

    /// <summary>Reads/writes state.json. Corrupt or missing files degrade to a default state.</summary>
    internal sealed class StateStore
    {
        private readonly string _path;
        private readonly Logger _log;

        public StateStore(string path, Logger log)
        {
            _path = path;
            _log = log;
        }

        public string Path => _path;

        public AppState Load()
        {
            try
            {
                if (!File.Exists(_path))
                    return new AppState();

                string text = File.ReadAllText(_path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(text))
                    return new AppState();

                var root = Json.ParseObject(text);
                var state = new AppState
                {
                    LastDailyDate = Json.GetString(root, "lastDailyDate") ?? "",
                    Index = Json.GetInt(root, "index") ?? 0,
                    Resolution = Json.GetString(root, "resolution") ?? "",
                    Urlbase = Json.GetString(root, "urlbase") ?? "",
                    UpdatedAt = Json.GetString(root, "updatedAt") ?? "",
                    Market = Json.GetString(root, "market") ?? "",
                    Sha256 = Json.GetString(root, "sha256") ?? ""
                };

                if (state.Index < 0 || state.Index > AppConfig.MaxIndex)
                    state.Index = 0;

                return state;
            }
            catch (Exception ex)
            {
                _log?.Warn("state.json 读取失败，使用默认状态: " + ex.Message);
                return new AppState();
            }
        }

        public void Save(AppState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            var root = new Dictionary<string, object>
            {
                ["lastDailyDate"] = state.LastDailyDate ?? "",
                ["index"] = state.Index,
                ["resolution"] = state.Resolution ?? "",
                ["urlbase"] = state.Urlbase ?? "",
                ["updatedAt"] = state.UpdatedAt ?? "",
                ["market"] = state.Market ?? "",
                ["sha256"] = state.Sha256 ?? ""
            };

            string json = Json.Serialize(root);
            string dir = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            // Write to a temp file first, then replace, so a crash never leaves a half-written file.
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));

            if (File.Exists(_path))
                File.Delete(_path);

            File.Move(tmp, _path);
        }

        public static string TodayString(DateTime localNow)
        {
            return localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static string IsoNow(DateTime localNow)
        {
            return localNow.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Pure index arithmetic for the 8-day window (0..7). Kept separate so --selftest can cover it.
    /// </summary>
    internal static class IndexNavigator
    {
        public const int MinIndex = 0;
        public const int MaxIndex = AppConfig.MaxIndex;

        public static bool IsValid(int index) => index >= MinIndex && index <= MaxIndex;

        /// <summary>Next picture: 7 wraps around to 0.</summary>
        public static int Next(int current)
        {
            if (!IsValid(current)) return MinIndex;
            return current >= MaxIndex ? MinIndex : current + 1;
        }

        /// <summary>Previous picture: 0 wraps around to 7.</summary>
        public static int Previous(int current)
        {
            if (!IsValid(current)) return MinIndex;
            return current <= MinIndex ? MaxIndex : current - 1;
        }
    }
}
