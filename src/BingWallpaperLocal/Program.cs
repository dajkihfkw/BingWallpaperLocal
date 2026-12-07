using System;
using System.IO;
using System.Windows.Forms;

namespace BingWallpaperLocal
{
    internal static class Program
    {
        public const string Version = "2.0";

        [STAThread]
        private static int Main(string[] args)
        {
            string command = (args == null || args.Length == 0)
                ? ""
                : args[0].TrimStart('-', '/').ToLowerInvariant();

            // Support both "--index 3" and "--index=3".
            string inlineValue = null;
            int eq = command.IndexOf('=');
            if (eq > 0)
            {
                inlineValue = command.Substring(eq + 1);
                command = command.Substring(0, eq);
            }

            // --selftest must not touch the real installation, so it gets its own temp directory
            // and its own logger before anything else happens.
            if (command == "selftest")
                return SelfTest.Run();

            AppPaths.EnsureInstallDir();

            var log = new Logger(AppPaths.LogFile);
            AppConfig config = AppConfig.Load(log);

            try
            {
                if (args == null || args.Length == 0)
                {
                    RunGui(log, config);
                    return 0;
                }

                switch (command)
                {
                    case "daily":
                        return DailyService.Run(log, config);

                    case "switch":
                        return SwitchRelative(log, config, +1);

                    case "previous":
                        return SwitchRelative(log, config, -1);

                    case "index":
                        return SwitchToIndex(log, config, args, inlineValue);

                    case "install":
                        return RunInstall(log, config);

                    case "uninstall":
                        return RunUninstall(log, config, args);

                    case "selftest":
                        return SelfTest.Run();

                    case "help":
                    case "h":
                    case "?":
                        ShowUsage(log);
                        return 0;

                    default:
                        log.Error("未知参数: " + args[0]);
                        ShowUsage(log);
                        return 2;
                }
            }
            catch (Exception ex)
            {
                log.Error("程序异常: " + ex.Message, ex);
                return 1;
            }
        }

        private static void RunGui(Logger log, AppConfig config)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            Application.ThreadException += (s, e) =>
            {
                log.Error("GUI 未处理异常: " + e.Exception.Message, e.Exception);
                MessageBox.Show(
                    "发生未预期的错误：" + Environment.NewLine + e.Exception.Message
                    + Environment.NewLine + Environment.NewLine + "日志：" + log.Path,
                    "BingWallpaperLocal",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            };

            Application.Run(new MainForm(log, config));
        }

        private static int SwitchRelative(Logger log, AppConfig config, int delta)
        {
            var state = new StateStore(AppPaths.StateFile, log);
            AppState current = state.Load();

            int start = current.Index;
            if (!IndexNavigator.IsValid(start))
                start = config.DaysAgo;

            int target = delta > 0 ? IndexNavigator.Next(start) : IndexNavigator.Previous(start);

            log.Info((delta > 0 ? "--switch" : "--previous") + "：" + start + " -> " + target);

            var updater = new WallpaperUpdater(config, log, state);
            UpdateResult result = updater.Apply(target, markDaily: false);

            // Manual switching must never make the daily task skip a day.
            return result.Success ? 0 : 1;
        }

        private static int SwitchToIndex(Logger log, AppConfig config, string[] args, string inlineValue)
        {
            int index;
            string raw = inlineValue ?? (args.Length >= 2 ? args[1] : null);

            if (raw != null)
            {
                if (!AppConfig.TryParseIndex(raw, out index))
                {
                    log.Error("--index 需要 0-7 的整数，收到: " + raw);
                    return 2;
                }
            }
            else if (!AppConfig.TryParseIndex(config.DaysAgo.ToString(), out index))
            {
                index = 0;
            }

            log.Info("--index " + index);

            var state = new StateStore(AppPaths.StateFile, log);
            var updater = new WallpaperUpdater(config, log, state);
            UpdateResult result = updater.Apply(index, markDaily: false);

            return result.Success ? 0 : 1;
        }

        private static int RunInstall(Logger log, AppConfig config)
        {
            InstallResult result = Installer.Install(log, config);
            if (!result.Success)
            {
                // Visible feedback only when a human is watching; scheduled runs are silent anyway.
                log.Error("--install 失败: " + result.Message);
            }
            return result.Success ? 0 : 1;
        }

        private static int RunUninstall(Logger log, AppConfig config, string[] args)
        {
            bool resetWallpaper = false;
            foreach (string arg in args)
            {
                if (string.Equals(arg.TrimStart('-', '/'), "reset-wallpaper", StringComparison.OrdinalIgnoreCase))
                {
                    resetWallpaper = true;
                }
            }

            InstallResult result = Installer.Uninstall(log, resetWallpaper);
            return result.Success ? 0 : 1;
        }

        private static void ShowUsage(Logger log)
        {
            log.Info(
                "BingWallpaperLocal v" + Version + " 用法：" + Environment.NewLine +
                "  （无参数）            打开图形界面" + Environment.NewLine +
                "  --daily               每日更新（不显示界面；今天已成功则退出 0）" + Environment.NewLine +
                "  --switch              下一张" + Environment.NewLine +
                "  --previous            上一张" + Environment.NewLine +
                "  --index N             最近第 N 天（0=今天，7=7 天前）" + Environment.NewLine +
                "  --install             安装/更新并立即更新一次" + Environment.NewLine +
                "  --uninstall           卸载（默认保留壁纸）" + Environment.NewLine +
                "  --uninstall --reset-wallpaper   卸载并恢复 Windows 默认壁纸" + Environment.NewLine +
                "  --selftest            离线自检，输出 PASS/FAIL" + Environment.NewLine +
                "  安装目录: " + AppPaths.InstallDir);
        }
    }
}
