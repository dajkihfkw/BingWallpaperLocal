using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BingWallpaperLocal
{
    internal sealed class WallpaperException : Exception
    {
        public WallpaperException(string message) : base(message) { }
        public WallpaperException(string message, Exception inner) : base(message, inner) { }
    }

    internal sealed class ImageInfo
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public long BmpBytes { get; set; }
    }

    /// <summary>
    /// Validates the downloaded JPEG, converts it to a 24-bit BMP (current.bmp) and applies it
    /// through a fixed user32.dll P/Invoke. No runtime code generation, no script host.
    /// </summary>
    internal static class WallpaperService
    {
        public const int MaxDimension = 8192;

        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        /// <summary>
        /// Verifies the JPEG header, decodes it, enforces the dimension cap and writes a BMP.
        /// The source file is never modified.
        /// </summary>
        public static ImageInfo ConvertJpegToBmp(string jpegPath, string bmpPath)
        {
            if (string.IsNullOrEmpty(jpegPath) || !File.Exists(jpegPath))
                throw new WallpaperException("图片文件不存在: " + jpegPath);

            byte[] header = ReadHeader(jpegPath, 4);
            if (header.Length < 3 || header[0] != 0xFF || header[1] != 0xD8 || header[2] != 0xFF)
                throw new WallpaperException("不是有效的 JPEG（文件头不是 FF D8 FF）");

            try
            {
                using (var fs = new FileStream(jpegPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var original = Image.FromStream(fs, useEmbeddedColorManagement: false, validateImageData: true))
                {
                    int w = original.Width;
                    int h = original.Height;

                    if (w <= 0 || h <= 0)
                        throw new WallpaperException("图片尺寸无效: " + w + "x" + h);
                    if (w > MaxDimension || h > MaxDimension)
                        throw new WallpaperException("图片尺寸超过上限 " + MaxDimension + ": " + w + "x" + h);

                    string dir = Path.GetDirectoryName(bmpPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    // 24-bit BMP: Windows keeps the file and re-reads it for every monitor.
                    using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.DrawImage(original, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);

                        bmp.Save(bmpPath, ImageFormat.Bmp);
                    }

                    return new ImageInfo
                    {
                        Width = w,
                        Height = h,
                        BmpBytes = new FileInfo(bmpPath).Length
                    };
                }
            }
            catch (WallpaperException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new WallpaperException("JPEG 解码失败: " + ex.Message, ex);
            }
        }

        /// <summary>Sets the desktop wallpaper. Local paths only; UNC is rejected.</summary>
        public static void SetWallpaper(string bmpPath)
        {
            if (string.IsNullOrEmpty(bmpPath))
                throw new WallpaperException("壁纸路径为空");
            if (!AppConfig.IsValidLocalPath(bmpPath))
                throw new WallpaperException("壁纸路径必须是本地路径（不支持 UNC）: " + bmpPath);
            if (!File.Exists(bmpPath))
                throw new WallpaperException("壁纸文件不存在: " + bmpPath);

            TrySetWallpaperStyle();

            int result = SystemParametersInfo(
                SPI_SETDESKWALLPAPER,
                0,
                bmpPath,
                SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);

            if (result == 0)
            {
                int err = Marshal.GetLastWin32Error();
                throw new WallpaperException("SystemParametersInfo 失败，错误码 " + err);
            }
        }

        /// <summary>
        /// Restores the Windows default wallpaper. Used only by --uninstall --reset-wallpaper.
        /// </summary>
        public static void ResetToDefaultWallpaper()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true))
                {
                    key?.SetValue("Wallpaper", "", RegistryValueKind.String);
                }
            }
            catch
            {
                // best effort
            }

            int result = SystemParametersInfo(
                SPI_SETDESKWALLPAPER,
                0,
                "",
                SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);

            if (result == 0)
                throw new WallpaperException("恢复默认壁纸失败，错误码 " + Marshal.GetLastWin32Error());
        }

        /// <summary>Wallpaper style = Fill (10). Purely cosmetic; failures are ignored.</summary>
        private static void TrySetWallpaperStyle()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true))
                {
                    if (key == null) return;
                    key.SetValue("WallpaperStyle", "10", RegistryValueKind.String);
                    key.SetValue("TileWallpaper", "0", RegistryValueKind.String);
                }
            }
            catch
            {
                // best effort
            }
        }

        private static byte[] ReadHeader(string path, int count)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var buffer = new byte[count];
                int read = fs.Read(buffer, 0, count);
                if (read == count) return buffer;

                var trimmed = new byte[Math.Max(read, 0)];
                Array.Copy(buffer, trimmed, trimmed.Length);
                return trimmed;
            }
        }
    }
}
