using System;
using System.Threading;

namespace BingWallpaperLocal
{
    /// <summary>
    /// --daily logic: once per local day, retry for up to 5 minutes (every 15 s) while Bing is
    /// unreachable, then give up and let the next logon / next 08:00 try again.
    /// </summary>
    internal static class DailyService
    {
        public static readonly TimeSpan DefaultRetryWindow = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan DefaultRetryInterval = TimeSpan.FromSeconds(15);

        /// <summary>Total retry budget. Overridden only by --selftest to keep it fast.</summary>
        public static TimeSpan RetryWindow = DefaultRetryWindow;

        /// <summary>Delay between attempts. Overridden only by --selftest to keep it fast.</summary>
        public static TimeSpan RetryInterval = DefaultRetryInterval;

        /// <summary>Test seam: lets --selftest drive the retry loop without real network calls.</summary>
        public static Func<UpdateResult> ApplyOverride;

        public static void ResetTestSeams()
        {
            RetryWindow = DefaultRetryWindow;
            RetryInterval = DefaultRetryInterval;
            ApplyOverride = null;
        }

        public static int Run(Logger log, AppConfig config)
        {
            var state = new StateStore(AppPaths.StateFile, log);
            AppState current = state.Load();

            string today = StateStore.TodayString(DateTime.Now);
            if (string.Equals(current.LastDailyDate, today, StringComparison.Ordinal))
            {
                log?.Info("--daily：今天（" + today + "）已成功更新过，退出 0");
                return 0;
            }

            log?.Info("--daily：开始更新，日期=" + today + "，" + config);

            var updater = new WallpaperUpdater(config, log, state);
            DateTime deadline = DateTime.Now.Add(RetryWindow);

            int attempt = 0;
            while (true)
            {
                attempt++;

                UpdateResult result = ApplyOverride != null
                    ? ApplyOverride()
                    : updater.Apply(0, markDaily: true);

                if (result != null && result.Success)
                {
                    log?.Info("--daily：第 " + attempt + " 次尝试成功，分辨率=" + result.Resolution
                              + "，sha256=" + result.Sha256);
                    return 0;
                }

                string reason = result?.Message ?? "未知错误";

                if (DateTime.Now.Add(RetryInterval) > deadline)
                {
                    log?.Error("--daily：重试 " + (attempt - 1) + " 次后仍失败（" + reason
                               + "），退出 1；下一个登录或次日 08:00 会再试");
                    return 1;
                }

                log?.Warn("--daily：第 " + attempt + " 次尝试失败（" + reason + "），15 秒后重试");

                try
                {
                    Thread.Sleep(RetryInterval);
                }
                catch (ThreadInterruptedException)
                {
                    return 1;
                }
            }
        }
    }
}
