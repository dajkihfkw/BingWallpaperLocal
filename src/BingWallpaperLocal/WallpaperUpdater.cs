using System;
using System.Globalization;
using System.IO;
using System.Net.Http;

namespace BingWallpaperLocal
{
    internal sealed class UpdateResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public int Index { get; set; }
        public string Resolution { get; set; }
        public string Sha256 { get; set; }
        public string Urlbase { get; set; }
        public ImageInfo Image { get; set; }
    }

    /// <summary>
    /// One-shot "fetch + validate + convert + apply + persist" pipeline.
    /// Used by --daily, --switch, --previous, --index and by the GUI.
    /// </summary>
    internal sealed class WallpaperUpdater
    {
        private readonly AppConfig _config;
        private readonly Logger _log;
        private readonly StateStore _state;
        private readonly HttpMessageHandler _handler;   // test seam, null in production
        private readonly bool _applyWallpaper;

        public WallpaperUpdater(AppConfig config, Logger log, StateStore state)
            : this(config, log, state, null, true)
        {
        }

        public WallpaperUpdater(AppConfig config, Logger log, StateStore state, HttpMessageHandler handler)
            : this(config, log, state, handler, true)
        {
        }

        /// <summary>
        /// <paramref name="applyWallpaper"/> is false only in --selftest, which must never touch the
        /// real desktop wallpaper.
        /// </summary>
        public WallpaperUpdater(AppConfig config, Logger log, StateStore state, HttpMessageHandler handler, bool applyWallpaper)
        {
            _config = config;
            _log = log;
            _state = state;
            _handler = handler;
            _applyWallpaper = applyWallpaper;
        }

        /// <summary>
        /// Applies the picture for <paramref name="index"/>. <paramref name="markDaily"/> is true only
        /// for --daily, so manual switching never makes the daily task skip a day.
        /// </summary>
        public UpdateResult Apply(int index, bool markDaily)
        {
            var result = new UpdateResult { Index = index };

            if (!IndexNavigator.IsValid(index))
            {
                result.Message = "索引超出范围（应为 0-7）: " + index;
                _log?.Error(result.Message);
                return result;
            }

            AppPaths.EnsureInstallDir();

            string tempJpeg = Path.Combine(AppPaths.TempDir, Guid.NewGuid().ToString("N") + ".jpg");
            string currentBmp = AppPaths.CurrentBmp;

            try
            {
                using (var client = _handler == null ? new BingClient(_log) : new BingClient(_log, _handler))
                {
                    BingMetadata meta = client.GetMetadata(index, _config.Market, _config.EnSearch);
                    _log?.Info("idx=" + index + " urlbase=" + meta.Urlbase);

                    DownloadResult download = client.DownloadImage(meta.Urlbase, _config.Resolution, tempJpeg);
                    _log?.Info(string.Format(
                        CultureInfo.InvariantCulture,
                        "已下载 {0}，分辨率={1}，字节={2}，sha256={3}",
                        download.Url, download.Resolution, download.Bytes, download.Sha256));

                    ImageInfo info = WallpaperService.ConvertJpegToBmp(tempJpeg, currentBmp);
                    _log?.Info(string.Format(
                        CultureInfo.InvariantCulture,
                        "已生成 current.bmp，{0}x{1}，{2} 字节",
                        info.Width, info.Height, info.BmpBytes));

                    if (_applyWallpaper)
                    {
                        WallpaperService.SetWallpaper(currentBmp);
                        _log?.Info("已应用壁纸: " + currentBmp);
                    }
                    else
                    {
                        _log?.Info("自检模式：跳过应用壁纸");
                    }

                    SaveDirectoryCopy(tempJpeg, index);

                    AppState state = _state.Load();
                    state.Index = index;
                    state.Resolution = download.Resolution;
                    state.Urlbase = meta.Urlbase;
                    state.Market = _config.Market;
                    state.Sha256 = download.Sha256;
                    state.UpdatedAt = StateStore.IsoNow(DateTime.Now);
                    if (markDaily)
                        state.LastDailyDate = StateStore.TodayString(DateTime.Now);

                    _state.Save(state);

                    result.Success = true;
                    result.Resolution = download.Resolution;
                    result.Sha256 = download.Sha256;
                    result.Urlbase = meta.Urlbase;
                    result.Image = info;
                    result.Message = "已切换到最近第 " + index + " 天，分辨率 " + download.Resolution;
                    return result;
                }
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = ex.Message;
                _log?.Error("更新失败（idx=" + index + "）: " + ex.Message, ex);
                return result;
            }
            finally
            {
                // Temp JPEGs are always removed; current.bmp stays for multi-monitor support.
                try
                {
                    if (File.Exists(tempJpeg))
                        File.Delete(tempJpeg);
                }
                catch (Exception ex)
                {
                    _log?.Warn("清理临时文件失败: " + ex.Message);
                }
            }
        }

        /// <summary>Directory mode (WallpaperPath): also keep a yyyy-MM-dd.jpg copy.</summary>
        private void SaveDirectoryCopy(string tempJpeg, int index)
        {
            if (string.IsNullOrEmpty(_config.WallpaperPath))
                return;

            try
            {
                Directory.CreateDirectory(_config.WallpaperPath);
                string name = DateTime.Now.AddDays(-index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jpg";
                string target = Path.Combine(_config.WallpaperPath, name);
                File.Copy(tempJpeg, target, overwrite: true);
                _log?.Info("目录模式已保存: " + target);
            }
            catch (Exception ex)
            {
                _log?.Warn("目录模式保存失败: " + ex.Message);
            }
        }
    }
}
