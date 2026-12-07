using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Text;

namespace BingWallpaperLocal
{
    internal sealed class TaskRegistrationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public int ExitCode { get; set; }
        public string Output { get; set; }
    }

    /// <summary>
    /// Builds a valid Task Scheduler 1.3 XML (daily 00:00 UTC + logon + PT2M) and registers it with
    /// schtasks.exe. schtasks is started with CreateNoWindow + UseShellExecute=false, so installing
    /// never flashes a console window.
    /// Only the task named BingWallpaperLocal is ever touched.
    /// </summary>
    internal static class TaskService
    {
        public const string TaskName = AppPaths.TaskName;
        public const string Namespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        /// <summary>Daily trigger boundary: 00:00 UTC (08:00 in China Standard Time).</summary>
        public const string DailyStartBoundaryUtc = "2024-01-01T00:00:00+00:00";

        public const string LogonDelay = "PT2M";
        public const string ExecutionTimeLimit = "PT10M";

        public static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    if (identity == null) return false;
                    if (identity.IsSystem) return true;

                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static string CurrentUserId()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    if (identity != null && !string.IsNullOrEmpty(identity.Name))
                        return identity.Name;
                }
            }
            catch
            {
                // fall through
            }

            string domain = Environment.UserDomainName;
            string user = Environment.UserName;
            return string.IsNullOrEmpty(domain) ? user : domain + "\\" + user;
        }

        /// <summary>
        /// Generates the task definition. Kept pure (no I/O) so --selftest can verify it offline.
        /// </summary>
        public static string BuildTaskXml(string userId, string exePath, string workingDirectory)
        {
            if (string.IsNullOrWhiteSpace(userId)) throw new ArgumentException("userId 不能为空", nameof(userId));
            if (string.IsNullOrWhiteSpace(exePath)) throw new ArgumentException("exePath 不能为空", nameof(exePath));
            if (string.IsNullOrWhiteSpace(workingDirectory)) throw new ArgumentException("workingDirectory 不能为空", nameof(workingDirectory));

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n");
            sb.Append("<Task version=\"1.3\" xmlns=\"").Append(Namespace).Append("\">\r\n");

            sb.Append("  <RegistrationInfo>\r\n");
            sb.Append("    <Description>").Append(Escape("Bing 每日壁纸（UHD）每日更新任务，由 BingWallpaperLocal v2.0 注册。")).Append("</Description>\r\n");
            sb.Append("  </RegistrationInfo>\r\n");

            // ---- Triggers -------------------------------------------------------
            // triggerBaseType is an xs:sequence: Enabled, StartBoundary, EndBoundary, Repetition, ExecutionTimeLimit.
            sb.Append("  <Triggers>\r\n");

            // 1) Daily at 00:00 UTC.
            sb.Append("    <CalendarTrigger>\r\n");
            sb.Append("      <Enabled>true</Enabled>\r\n");
            sb.Append("      <StartBoundary>").Append(Escape(DailyStartBoundaryUtc)).Append("</StartBoundary>\r\n");
            sb.Append("      <ScheduleByDay>\r\n");
            sb.Append("        <DaysInterval>1</DaysInterval>\r\n");
            sb.Append("      </ScheduleByDay>\r\n");
            sb.Append("    </CalendarTrigger>\r\n");

            // 2) At logon, delayed by 2 minutes.
            sb.Append("    <LogonTrigger>\r\n");
            sb.Append("      <Enabled>true</Enabled>\r\n");
            sb.Append("      <UserId>").Append(Escape(userId)).Append("</UserId>\r\n");
            sb.Append("      <Delay>").Append(LogonDelay).Append("</Delay>\r\n");
            sb.Append("    </LogonTrigger>\r\n");

            sb.Append("  </Triggers>\r\n");

            // ---- Principals -----------------------------------------------------
            sb.Append("  <Principals>\r\n");
            sb.Append("    <Principal id=\"Author\">\r\n");
            sb.Append("      <UserId>").Append(Escape(userId)).Append("</UserId>\r\n");
            sb.Append("      <LogonType>InteractiveToken</LogonType>\r\n");
            sb.Append("      <RunLevel>LeastPrivilege</RunLevel>\r\n");
            sb.Append("    </Principal>\r\n");
            sb.Append("  </Principals>\r\n");

            // ---- Settings -------------------------------------------------------
            // settingsType is xs:all, but we still emit the canonical order used by Windows exports.
            sb.Append("  <Settings>\r\n");
            sb.Append("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n");
            sb.Append("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n");
            sb.Append("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n");
            sb.Append("    <AllowHardTerminate>true</AllowHardTerminate>\r\n");
            sb.Append("    <StartWhenAvailable>true</StartWhenAvailable>\r\n");
            // Deliberately false: the program retries the network itself, so a Wi-Fi that is not
            // up yet at boot must not cause the run to be skipped.
            sb.Append("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n");
            sb.Append("    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n");
            sb.Append("    <Enabled>true</Enabled>\r\n");
            sb.Append("    <Hidden>false</Hidden>\r\n");
            sb.Append("    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n");
            sb.Append("    <WakeToRun>false</WakeToRun>\r\n");
            sb.Append("    <ExecutionTimeLimit>").Append(ExecutionTimeLimit).Append("</ExecutionTimeLimit>\r\n");
            sb.Append("    <Priority>7</Priority>\r\n");
            sb.Append("  </Settings>\r\n");

            // ---- Actions --------------------------------------------------------
            // Command is a pathType: Windows' own exports never quote the path here, and quoting it
            // can make the quotes part of the path. Spaces are handled natively by Task Scheduler.
            sb.Append("  <Actions Context=\"Author\">\r\n");
            sb.Append("    <Exec>\r\n");
            sb.Append("      <Command>").Append(Escape(exePath)).Append("</Command>\r\n");
            sb.Append("      <Arguments>--daily</Arguments>\r\n");
            sb.Append("      <WorkingDirectory>").Append(Escape(workingDirectory)).Append("</WorkingDirectory>\r\n");
            sb.Append("    </Exec>\r\n");
            sb.Append("  </Actions>\r\n");

            sb.Append("</Task>\r\n");
            return sb.ToString();
        }

        public static bool IsTaskRegistered()
        {
            TaskRegistrationResult result = RunSchtasks("/Query /TN \"" + TaskName + "\"");
            return result.Success;
        }

        /// <summary>Creates or updates the single BingWallpaperLocal task. Repeat installs update in place.</summary>
        public static TaskRegistrationResult Register(string userId, string exePath, string workingDirectory, Logger log)
        {
            string xml = BuildTaskXml(userId, exePath, workingDirectory);

            // schtasks expects a Unicode (UTF-16) XML file; write it inside our own temp folder.
            string xmlPath = Path.Combine(AppPaths.TempDir, "task-" + Guid.NewGuid().ToString("N") + ".xml");

            try
            {
                AppPaths.EnsureInstallDir();
                File.WriteAllText(xmlPath, xml, new UnicodeEncoding(bigEndian: false, byteOrderMark: true));

                string args = "/Create /TN \"" + TaskName + "\" /XML \"" + xmlPath + "\" /F";
                TaskRegistrationResult result = RunSchtasks(args);

                if (result.Success)
                    log?.Info("计划任务已注册/更新: " + TaskName);
                else
                    log?.Error("计划任务注册失败（退出码 " + result.ExitCode + "）: " + result.Output);

                return result;
            }
            catch (Exception ex)
            {
                log?.Error("计划任务注册异常: " + ex.Message, ex);
                return new TaskRegistrationResult { Success = false, Message = ex.Message, ExitCode = -1 };
            }
            finally
            {
                try
                {
                    if (File.Exists(xmlPath))
                        File.Delete(xmlPath);
                }
                catch
                {
                    // best effort
                }
            }
        }

        /// <summary>Deletes only the BingWallpaperLocal task. The original \star2000\BingWallpaper is never touched.</summary>
        public static TaskRegistrationResult Unregister(Logger log)
        {
            if (!IsTaskRegistered())
            {
                log?.Info("计划任务不存在，无需删除: " + TaskName);
                return new TaskRegistrationResult { Success = true, Message = "任务不存在" };
            }

            TaskRegistrationResult result = RunSchtasks("/Delete /TN \"" + TaskName + "\" /F");

            if (result.Success)
                log?.Info("计划任务已删除: " + TaskName);
            else
                log?.Warn("计划任务删除失败（退出码 " + result.ExitCode + "）: " + result.Output);

            return result;
        }

        /// <summary>
        /// Runs schtasks.exe without ever showing a window.
        /// </summary>
        public static TaskRegistrationResult RunSchtasks(string arguments)
        {
            string schtasks = ResolveSchtasksPath();

            var psi = new ProcessStartInfo
            {
                FileName = schtasks,
                Arguments = arguments,
                UseShellExecute = false,      // no shell, no window
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            try
            {
                using (var process = new Process { StartInfo = psi })
                {
                    process.Start();

                    string stdout = process.StandardOutput.ReadToEnd();
                    string stderr = process.StandardError.ReadToEnd();

                    if (!process.WaitForExit(30000))
                    {
                        try { process.Kill(); } catch { /* ignore */ }
                        return new TaskRegistrationResult
                        {
                            Success = false,
                            ExitCode = -1,
                            Output = "schtasks 超时",
                            Message = "schtasks 超时"
                        };
                    }

                    string combined = (stdout ?? "").Trim();
                    if (!string.IsNullOrWhiteSpace(stderr))
                        combined += Environment.NewLine + stderr.Trim();

                    return new TaskRegistrationResult
                    {
                        Success = process.ExitCode == 0,
                        ExitCode = process.ExitCode,
                        Output = combined,
                        Message = combined
                    };
                }
            }
            catch (Exception ex)
            {
                return new TaskRegistrationResult
                {
                    Success = false,
                    ExitCode = -1,
                    Output = ex.Message,
                    Message = ex.Message
                };
            }
        }

        private static string ResolveSchtasksPath()
        {
            // Absolute path: avoids PATH hijacking and avoids spawning anything else.
            try
            {
                string system = Environment.SystemDirectory;
                if (!string.IsNullOrEmpty(system))
                {
                    string candidate = Path.Combine(system, "schtasks.exe");
                    if (File.Exists(candidate))
                        return candidate;
                }
            }
            catch
            {
                // fall through
            }

            return "schtasks.exe";
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";

            var sb = new StringBuilder(value.Length + 16);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&apos;"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        public static string DescribeTriggers()
        {
            return "每天 00:00 UTC + 登录后延迟 " + LogonDelay;
        }

        public static string FormatUtcNow()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }
    }
}
