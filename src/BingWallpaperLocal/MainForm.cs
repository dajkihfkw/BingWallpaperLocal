using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BingWallpaperLocal
{
    /// <summary>
    /// Chinese WinForms UI. Switching a picture never touches the daily task, and every long
    /// operation runs on a background thread so the window stays responsive.
    /// </summary>
    internal sealed class MainForm : Form
    {
        private readonly Logger _log;
        private readonly AppConfig _config;
        private readonly StateStore _state;

        private Label _lblInstalled;
        private Label _lblIndex;
        private Label _lblResolution;
        private Label _lblUpdated;
        private Label _lblBusy;

        private Button _btnPrevious;
        private Button _btnNext;
        private Button _btnToday;
        private Button _btnApplyIndex;
        private ComboBox _cmbDay;

        private Button _btnInstall;
        private Button _btnUninstall;
        private Button _btnOpenDir;
        private Button _btnViewLog;

        private ProgressBar _progress;

        private bool _busy;

        public MainForm(Logger log, AppConfig config)
        {
            _log = log;
            _config = config;
            _state = new StateStore(AppPaths.StateFile, log);

            BuildUi();
            RefreshStatus();
        }

        // ------------------------------------------------------------------ UI construction

        private void BuildUi()
        {
            Text = "Bing 每日壁纸 v" + Program.Version;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(560, 430);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            // ---- status group ----
            var grpStatus = new GroupBox
            {
                Text = "状态",
                Location = new Point(12, 10),
                Size = new Size(536, 112)
            };

            _lblInstalled = MakeLabel(new Point(16, 26), "已安装：—");
            _lblIndex = MakeLabel(new Point(16, 50), "当前索引：—");
            _lblResolution = MakeLabel(new Point(16, 74), "分辨率：—");
            _lblUpdated = MakeLabel(new Point(280, 50), "更新时间：—");

            grpStatus.Controls.AddRange(new Control[]
            {
                _lblInstalled, _lblIndex, _lblResolution, _lblUpdated
            });

            // ---- switch group ----
            var grpSwitch = new GroupBox
            {
                Text = "切换壁纸（只改当前壁纸，不影响每日任务）",
                Location = new Point(12, 130),
                Size = new Size(536, 106)
            };

            _btnPrevious = MakeButton(new Point(16, 28), new Size(96, 32), "上一张", OnPrevious);
            _btnNext = MakeButton(new Point(120, 28), new Size(96, 32), "下一张", OnNext);
            _btnToday = MakeButton(new Point(224, 28), new Size(96, 32), "今天", OnToday);

            var lblDay = MakeLabel(new Point(16, 72), "最近第");
            _cmbDay = new ComboBox
            {
                Location = new Point(72, 68),
                Size = new Size(150, 24),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            for (int i = 0; i <= AppConfig.MaxIndex; i++)
            {
                _cmbDay.Items.Add(i == 0 ? "0（今天）" : i + " 天前");
            }
            _cmbDay.SelectedIndex = 0;

            _btnApplyIndex = MakeButton(new Point(232, 66), new Size(96, 30), "切换", OnApplyIndex);

            grpSwitch.Controls.AddRange(new Control[]
            {
                _btnPrevious, _btnNext, _btnToday, lblDay, _cmbDay, _btnApplyIndex
            });

            // ---- manage group ----
            var grpManage = new GroupBox
            {
                Text = "管理",
                Location = new Point(12, 244),
                Size = new Size(536, 66)
            };

            _btnInstall = MakeButton(new Point(16, 22), new Size(110, 32), "安装/更新", OnInstall);
            _btnUninstall = MakeButton(new Point(134, 22), new Size(110, 32), "卸载", OnUninstall);
            _btnOpenDir = MakeButton(new Point(252, 22), new Size(110, 32), "打开目录", OnOpenDir);
            _btnViewLog = MakeButton(new Point(370, 22), new Size(110, 32), "查看日志", OnViewLog);

            grpManage.Controls.AddRange(new Control[]
            {
                _btnInstall, _btnUninstall, _btnOpenDir, _btnViewLog
            });

            // ---- progress + busy label ----
            _progress = new ProgressBar
            {
                Location = new Point(12, 322),
                Size = new Size(536, 14),
                Style = ProgressBarStyle.Marquee,
                Visible = false
            };

            _lblBusy = MakeLabel(new Point(12, 344), "就绪");
            _lblBusy.ForeColor = Color.FromArgb(64, 64, 64);

            var lblHint = MakeLabel(new Point(12, 372), "安装目录：" + AppPaths.InstallDir);
            lblHint.ForeColor = Color.FromArgb(96, 96, 96);
            lblHint.AutoEllipsis = true;
            lblHint.Size = new Size(536, 20);

            var lblNet = MakeLabel(new Point(12, 396), "仅访问 www.bing.com · 无自动更新 · 无遥测");
            lblNet.ForeColor = Color.FromArgb(120, 120, 120);

            Controls.AddRange(new Control[]
            {
                grpStatus, grpSwitch, grpManage, _progress, _lblBusy, lblHint, lblNet
            });

            FormClosing += OnFormClosing;
        }

        private static Label MakeLabel(Point location, string text)
        {
            return new Label
            {
                Location = location,
                AutoSize = true,
                Text = text
            };
        }

        private static Button MakeButton(Point location, Size size, string text, EventHandler handler)
        {
            var button = new Button
            {
                Location = location,
                Size = size,
                Text = text,
                UseVisualStyleBackColor = true
            };
            button.Click += handler;
            return button;
        }

        // ------------------------------------------------------------------ status

        private void RefreshStatus()
        {
            bool installed = Installer.IsInstalled();
            AppState state = _state.Load();

            _lblInstalled.Text = "已安装：" + (installed ? "是" : "否（请先点击“安装/更新”）");
            _lblInstalled.ForeColor = installed ? Color.FromArgb(0, 120, 60) : Color.FromArgb(170, 60, 0);

            _lblIndex.Text = "当前索引：" + state.Index + (state.Index == 0 ? "（今天）" : "（" + state.Index + " 天前）");
            _lblResolution.Text = "分辨率：" + (string.IsNullOrEmpty(state.Resolution) ? _config.Resolution + "（默认）" : state.Resolution);
            _lblUpdated.Text = "更新时间：" + (string.IsNullOrEmpty(state.UpdatedAt) ? "—" : state.UpdatedAt);

            if (IndexNavigator.IsValid(state.Index) && _cmbDay.SelectedIndex != state.Index)
                _cmbDay.SelectedIndex = state.Index;

            // Switching requires an installation.
            _btnPrevious.Enabled = installed && !_busy;
            _btnNext.Enabled = installed && !_busy;
            _btnToday.Enabled = installed && !_busy;
            _btnApplyIndex.Enabled = installed && !_busy;
            _cmbDay.Enabled = installed && !_busy;

            _btnInstall.Enabled = !_busy;
            _btnUninstall.Enabled = !_busy;
            _btnOpenDir.Enabled = !_busy;
            _btnViewLog.Enabled = !_busy;
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _progress.Visible = busy;
            _lblBusy.Text = message;
            RefreshStatus();
        }

        // ------------------------------------------------------------------ handlers

        private async void OnPrevious(object sender, EventArgs e)
        {
            AppState state = _state.Load();
            await ApplyAsync(IndexNavigator.Previous(state.Index));
        }

        private async void OnNext(object sender, EventArgs e)
        {
            AppState state = _state.Load();
            await ApplyAsync(IndexNavigator.Next(state.Index));
        }

        private async void OnToday(object sender, EventArgs e)
        {
            await ApplyAsync(0);
        }

        private async void OnApplyIndex(object sender, EventArgs e)
        {
            int index = _cmbDay.SelectedIndex;
            if (!IndexNavigator.IsValid(index))
                index = 0;

            await ApplyAsync(index);
        }

        private async Task ApplyAsync(int index)
        {
            if (_busy) return;

            SetBusy(true, "正在切换到最近第 " + index + " 天…");

            try
            {
                var updater = new WallpaperUpdater(_config, _log, _state);
                UpdateResult result = await Task.Run(() => updater.Apply(index, markDaily: false));

                if (result.Success)
                {
                    SetBusy(false, "已切换到最近第 " + index + " 天，分辨率 " + result.Resolution);
                }
                else
                {
                    SetBusy(false, "切换失败");
                    ShowFailure("切换壁纸失败", result.Message);
                }
            }
            catch (Exception ex)
            {
                _log.Error("GUI 切换异常: " + ex.Message, ex);
                SetBusy(false, "切换失败");
                ShowFailure("切换壁纸失败", ex.Message);
            }
        }

        private async void OnInstall(object sender, EventArgs e)
        {
            if (_busy) return;

            SetBusy(true, "正在安装并更新壁纸…");

            try
            {
                InstallResult result = await Task.Run(() => Installer.Install(_log, _config));

                if (result.Success)
                {
                    SetBusy(false, "安装完成");
                    MessageBox.Show(this, result.Message, "安装/更新",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    SetBusy(false, "安装失败");
                    ShowFailure("安装失败", result.Message);
                }
            }
            catch (Exception ex)
            {
                _log.Error("GUI 安装异常: " + ex.Message, ex);
                SetBusy(false, "安装失败");
                ShowFailure("安装失败", ex.Message);
            }
        }

        private async void OnUninstall(object sender, EventArgs e)
        {
            if (_busy) return;

            DialogResult confirm = MessageBox.Show(
                this,
                "确定要卸载吗？" + Environment.NewLine + Environment.NewLine
                + "将删除计划任务 " + TaskService.TaskName + " 和安装目录中的文件。" + Environment.NewLine
                + "当前壁纸会保留。",
                "卸载",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes)
                return;

            SetBusy(true, "正在卸载…");

            try
            {
                InstallResult result = await Task.Run(() => Installer.Uninstall(_log, resetWallpaper: false));

                SetBusy(false, result.Success ? "卸载完成" : "卸载失败");

                MessageBox.Show(this, result.Message + Environment.NewLine + Environment.NewLine
                                + (AppPaths.IsRunningFromInstallDir()
                                    ? "本窗口关闭后程序文件会被自动清理。"
                                    : "本程序是从其他位置运行的，安装目录中的 exe 也已删除。"),
                    "卸载",
                    MessageBoxButtons.OK,
                    result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);

                if (result.Success && AppPaths.IsRunningFromInstallDir())
                    Close();
            }
            catch (Exception ex)
            {
                _log.Error("GUI 卸载异常: " + ex.Message, ex);
                SetBusy(false, "卸载失败");
                ShowFailure("卸载失败", ex.Message);
            }
        }

        private void OnOpenDir(object sender, EventArgs e)
        {
            try
            {
                AppPaths.EnsureInstallDir();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = AppPaths.InstallDir,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                _log.Warn("打开目录失败: " + ex.Message);
                MessageBox.Show(this, "无法打开目录：" + ex.Message + Environment.NewLine + AppPaths.InstallDir,
                    "打开目录", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnViewLog(object sender, EventArgs e)
        {
            try
            {
                if (!File.Exists(AppPaths.LogFile))
                {
                    MessageBox.Show(this, "日志文件尚不存在：" + Environment.NewLine + AppPaths.LogFile,
                        "查看日志", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = AppPaths.LogFile,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                // Fall back to an in-app viewer when no file association is available.
                ShowLogWindow();
                _log.Warn("用默认程序打开日志失败，已改为内置查看: " + ex.Message);
            }
        }

        private void ShowLogWindow()
        {
            using (var form = new Form
            {
                Text = "日志 - " + AppPaths.LogFile,
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(820, 520),
                MinimizeBox = false,
                ShowInTaskbar = false
            })
            {
                var box = new TextBox
                {
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Both,
                    WordWrap = false,
                    Dock = DockStyle.Fill,
                    Font = new Font("Consolas", 9F),
                    Text = _log.ReadTail(500)
                };

                form.Controls.Add(box);
                form.ShowDialog(this);
            }
        }

        private void ShowFailure(string title, string message)
        {
            MessageBox.Show(this,
                message + Environment.NewLine + Environment.NewLine + "日志：" + _log.Path,
                title,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_busy) return;

            // Cancel the close so a download is never interrupted halfway.
            e.Cancel = true;
            MessageBox.Show(this, "正在操作，请稍候…", "BingWallpaperLocal",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _lblInstalled?.Dispose();
                _lblIndex?.Dispose();
                _lblResolution?.Dispose();
                _lblUpdated?.Dispose();
                _lblBusy?.Dispose();
                _btnPrevious?.Dispose();
                _btnNext?.Dispose();
                _btnToday?.Dispose();
                _btnApplyIndex?.Dispose();
                _cmbDay?.Dispose();
                _btnInstall?.Dispose();
                _btnUninstall?.Dispose();
                _btnOpenDir?.Dispose();
                _btnViewLog?.Dispose();
                _progress?.Dispose();
            }

            base.Dispose(disposing);
        }

        private static string FormatNow()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
    }
}
