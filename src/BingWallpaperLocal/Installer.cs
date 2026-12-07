using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace BingWallpaperLocal
{
    internal sealed class InstallResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public bool TaskRegistered { get; set; }
        public UpdateResult FirstRun { get; set; }
    }

    /// <summary>
    /// --install / --uninstall. Everything happens under %LOCALAPPDATA%, no admin rights needed.
    /// </summary>
    internal static class Installer
    {
        public static bool IsInstalled()
        {
            return File.Exists(AppPaths.InstalledExePath);
        }

        public static InstallResult Install(Logger log, AppConfig config)
        {
            var result = new InstallResult();

            // An elevated session would silently create a task that later fails to run as a normal user.
            if (TaskService.IsElevated())
            {
                result.Success = false;
                result.Message = "检测到管理员/高权限会话，拒绝安装。请以普通用户身份运行 --install。";
                log?.Error(result.Message);
                return result;
            }

            try
            {
                AppPaths.EnsureInstallDir();

                // 1) Copy ourselves into the install directory.
                string source = AppPaths.CurrentExePath;
                string target = AppPaths.InstalledExePath;

                if (!AppPaths.IsRunningFromInstallDir())
                {
                    if (!File.Exists(source))
                    {
                        result.Success = false;
                        result.Message = "找不到当前可执行文件: " + source;
                        log?.Error(result.Message);
                        return result;
                    }

                    File.Copy(source, target, overwrite: true);
                    log?.Info("已复制到安装目录: " + target);
                }
                else
                {
                    log?.Info("已在安装目录中运行，跳过复制: " + target);
                }

                // 2) Register (or update) the single scheduled task.
                TaskRegistrationResult reg = TaskService.Register(
                    TaskService.CurrentUserId(),
                    target,
                    AppPaths.InstallDir,
                    log);

                result.TaskRegistered = reg.Success;
                if (!reg.Success)
                {
                    result.Success = false;
                    result.Message = "计划任务注册失败: " + (reg.Output ?? "").Trim();
                    return result;
                }

                // 3) Run the daily update once, right now.
                var state = new StateStore(AppPaths.StateFile, log);
                var updater = new WallpaperUpdater(config, log, state);
                result.FirstRun = updater.Apply(0, markDaily: true);

                result.Success = true;
                result.Message = result.FirstRun != null && result.FirstRun.Success
                    ? "安装完成，已立即更新一次壁纸。"
                    : "安装完成，但首次更新失败（稍后由计划任务重试）: " + (result.FirstRun?.Message ?? "");

                log?.Info(result.Message);
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "安装失败: " + ex.Message;
                log?.Error(result.Message, ex);
                return result;
            }
        }

        public static InstallResult Uninstall(Logger log, bool resetWallpaper)
        {
            var result = new InstallResult();

            try
            {
                // 1) Remove only our task.
                TaskService.Unregister(log);

                // 2) Optionally restore the Windows default wallpaper.
                if (resetWallpaper)
                {
                    try
                    {
                        WallpaperService.ResetToDefaultWallpaper();
                        log?.Info("已恢复 Windows 默认壁纸");
                    }
                    catch (Exception ex)
                    {
                        log?.Warn("恢复默认壁纸失败: " + ex.Message);
                    }
                }
                else
                {
                    log?.Info("保留当前壁纸（未指定 --reset-wallpaper）");
                }

                // 3) Delete files. The running exe cannot be deleted, so schedule a delayed self-delete.
                bool selfDelete = AppPaths.IsRunningFromInstallDir();

                DeleteIfExists(AppPaths.StateFile, log);
                DeleteIfExists(AppPaths.CurrentBmp, log);
                DeleteIfExists(AppPaths.StateFile + ".tmp", log);

                if (!selfDelete)
                {
                    DeleteIfExists(AppPaths.InstalledExePath, log);
                }

                // Log file last, so the lines above are still recorded.
                DeleteIfExists(AppPaths.LogFile, log);

                if (selfDelete)
                {
                    ScheduleSelfDelete(AppPaths.InstalledExePath, AppPaths.InstallDir, log);
                }
                else
                {
                    DeleteDirectoryIfExists(AppPaths.TempDir, log);
                    DeleteDirectoryIfExists(AppPaths.InstallDir, log);
                }

                result.Success = true;
                result.Message = selfDelete
                    ? "卸载完成，程序退出后将自动清理剩余文件。"
                    : "卸载完成。";

                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "卸载失败: " + ex.Message;
                log?.Error(result.Message, ex);
                return result;
            }
        }

        private static void DeleteIfExists(string path, Logger log)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    log?.Info("已删除: " + path);
                }
            }
            catch (Exception ex)
            {
                log?.Warn("删除失败 " + path + ": " + ex.Message);
            }
        }

        private static void DeleteDirectoryIfExists(string dir, Logger log)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                    log?.Info("已删除目录: " + dir);
                }
            }
            catch (Exception ex)
            {
                log?.Warn("删除目录失败 " + dir + ": " + ex.Message);
            }
        }

        /// <summary>
        /// The exe is locked while running, so a detached cmd waits ~3 s (ping loopback), then deletes
        /// the exe and the install directory. Started hidden: no console flash.
        /// </summary>
        private static void ScheduleSelfDelete(string exePath, string installDir, Logger log)
        {
            try
            {
                string command = "/c ping 127.0.0.1 -n 4 > nul & del /f /q \"" + exePath
                                 + "\" & rmdir /s /q \"" + installDir + "\"";

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = command,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                Process.Start(psi);
                log?.Info("已安排退出后自删除: " + exePath);
            }
            catch (Exception ex)
            {
                log?.Warn("安排自删除失败: " + ex.Message);
            }
        }

        public static string DescribeInstallDir()
        {
            var sb = new StringBuilder();
            sb.AppendLine("安装目录: " + AppPaths.InstallDir);
            sb.AppendLine("可执行文件: " + AppPaths.InstalledExePath);
            sb.AppendLine("状态文件: " + AppPaths.StateFile);
            sb.AppendLine("日志文件: " + AppPaths.LogFile);
            return sb.ToString();
        }
    }
}
