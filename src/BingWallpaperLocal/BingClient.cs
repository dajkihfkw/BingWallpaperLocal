using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BingWallpaperLocal
{
    internal sealed class BingMetadata
    {
        public string Urlbase { get; set; }
        public string Copyright { get; set; }
        public string Title { get; set; }
    }

    internal sealed class DownloadResult
    {
        /// <summary>Resolution that actually worked (may differ from the request if UHD fell back).</summary>
        public string Resolution { get; set; }
        public string Sha256 { get; set; }
        public long Bytes { get; set; }
        public string Url { get; set; }
    }

    internal class BingException : Exception
    {
        public BingException(string message) : base(message) { }
        public BingException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>
    /// The only component allowed to touch the network.
    /// Hard rules enforced here:
    ///   * https only, Bing hosts only, no IP literals, no userinfo, no cross-host redirects
    ///   * urlbase must match ^/th\?id=[A-Za-z0-9_.-]+$
    ///   * 30 s timeout, 1 MB metadata cap, 50 MB image cap
    ///   * JPEG magic (FF D8 FF) verified before anything tries to decode the file
    /// </summary>
    internal sealed class BingClient : IDisposable
    {
        public const int TimeoutSeconds = 30;
        public const int MaxMetadataBytes = 1 * 1024 * 1024;          // 1 MB
        public const long MaxImageBytes = 50L * 1024 * 1024;          // 50 MB
        public const int MaxRedirects = 3;
        public const string FallbackResolution = "1920x1080";

        // \z instead of $: in .NET, $ also matches just before a trailing newline, which would let
        // "/th?id=abc\n" slip through.
        private static readonly Regex UrlbaseRegex =
            new Regex(@"\A/th\?id=[A-Za-z0-9_.-]+\z", RegexOptions.CultureInvariant);

        private readonly Logger _log;
        private readonly HttpClient _http;
        private readonly bool _ownsHandler;

        public BingClient(Logger log)
            : this(log, null)
        {
        }

        /// <summary>Test seam: pass a handler to run fully offline.</summary>
        public BingClient(Logger log, HttpMessageHandler handler)
        {
            _log = log;

            if (handler != null)
            {
                _http = new HttpClient(handler, disposeHandler: true);
                _ownsHandler = true;
            }
            else
            {
                var real = new HttpClientHandler
                {
                    // Redirects are followed manually so every hop can be validated.
                    AllowAutoRedirect = false,
                    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
                };
                _http = new HttpClient(real, disposeHandler: true);
                _ownsHandler = true;
            }

            _http.Timeout = TimeSpan.FromSeconds(TimeoutSeconds);
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("BingWallpaperLocal/2.0 (+local; no-telemetry)");
            _http.DefaultRequestHeaders.Accept.ParseAdd("*/*");
        }

        // ---------------------------------------------------------------- validation

        public static bool IsValidUrlbase(string urlbase)
        {
            if (string.IsNullOrEmpty(urlbase)) return false;
            if (urlbase.Length > 200) return false;
            return UrlbaseRegex.IsMatch(urlbase);
        }

        /// <summary>
        /// Bing hosts only. Rejects IP literals, userinfo tricks (www.bing.com@evil.com),
        /// non-https schemes and non-standard ports.
        /// </summary>
        public static bool IsAllowedUri(Uri uri)
        {
            if (uri == null) return false;
            if (!uri.IsAbsoluteUri) return false;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
            if (!uri.IsDefaultPort && uri.Port != 443) return false;
            if (uri.HostNameType == UriHostNameType.IPv4 || uri.HostNameType == UriHostNameType.IPv6) return false;

            return IsAllowedHost(uri.Host);
        }

        public static bool IsAllowedHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;

            string h = host.Trim().TrimEnd('.').ToLowerInvariant();
            if (h.Length == 0) return false;

            // Reject anything that looks like an IP literal, even if Uri.HostNameType said otherwise.
            if (IPAddress.TryParse(h, out _)) return false;
            if (h.IndexOf(':') >= 0) return false;      // IPv6 leftovers
            if (h.IndexOf('@') >= 0) return false;      // userinfo smuggled into a host string

            if (h == "bing.com" || h == "www.bing.com" || h == "bing.net") return true;
            if (h.EndsWith(".bing.com", StringComparison.Ordinal)) return true;
            if (h.EndsWith(".bing.net", StringComparison.Ordinal)) return true;

            return false;
        }

        public static string BuildMetadataUrl(int idx, string market, int ensearch)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "https://www.bing.com/HPImageArchive.aspx?format=js&idx={0}&n=1&mkt={1}&ensearch={2}",
                idx,
                market,
                ensearch == 1 ? 1 : 0);
        }

        public static string BuildImageUrl(string urlbase, string resolution)
        {
            if (!IsValidUrlbase(urlbase))
                throw new BingException("urlbase 校验失败: " + urlbase);
            if (!AppConfig.IsValidResolution(resolution))
                throw new BingException("分辨率无效: " + resolution);

            return "https://www.bing.com" + urlbase + "_" + resolution + ".jpg";
        }

        // ---------------------------------------------------------------- metadata

        public BingMetadata GetMetadata(int idx, string market, int ensearch)
        {
            string url = BuildMetadataUrl(idx, market, ensearch);
            byte[] body = GetBytes(new Uri(url), MaxMetadataBytes, "元数据");

            string text;
            try
            {
                text = new UTF8Encoding(false).GetString(body);
            }
            catch (Exception ex)
            {
                throw new BingException("元数据解码失败", ex);
            }

            return ParseMetadata(text);
        }

        /// <summary>Parses the HPImageArchive payload and validates urlbase.</summary>
        public static BingMetadata ParseMetadata(string json)
        {
            Dictionary<string, object> root;
            try
            {
                root = Json.ParseObject(json);
            }
            catch (JsonException ex)
            {
                throw new BingException("元数据 JSON 解析失败: " + ex.Message, ex);
            }

            List<object> images = Json.GetArray(root, "images");
            if (images == null || images.Count == 0)
                throw new BingException("元数据缺少 images 数组");

            if (!(images[0] is Dictionary<string, object> first))
                throw new BingException("元数据 images[0] 不是对象");

            string urlbase = Json.GetString(first, "urlbase");
            if (!IsValidUrlbase(urlbase))
                throw new BingException("urlbase 校验失败: " + (urlbase ?? "(null)"));

            return new BingMetadata
            {
                Urlbase = urlbase,
                Copyright = Json.GetString(first, "copyright"),
                Title = Json.GetString(first, "title")
            };
        }

        // ---------------------------------------------------------------- image

        /// <summary>
        /// Downloads the picture to <paramref name="destPath"/>. If the requested resolution is
        /// not available (404), falls back to 1920x1080 and logs a WARN.
        /// </summary>
        public DownloadResult DownloadImage(string urlbase, string requestedResolution, string destPath)
        {
            if (!IsValidUrlbase(urlbase))
                throw new BingException("urlbase 校验失败: " + urlbase);
            if (!AppConfig.IsValidResolution(requestedResolution))
                throw new BingException("分辨率无效: " + requestedResolution);

            try
            {
                return DownloadOnce(urlbase, requestedResolution, destPath);
            }
            catch (BingNotFoundException) when (!string.Equals(requestedResolution, FallbackResolution, StringComparison.OrdinalIgnoreCase))
            {
                _log?.Warn("分辨率 " + requestedResolution + " 不可用（404），回退到 " + FallbackResolution);
                return DownloadOnce(urlbase, FallbackResolution, destPath);
            }
        }

        private DownloadResult DownloadOnce(string urlbase, string resolution, string destPath)
        {
            string url = BuildImageUrl(urlbase, resolution);
            byte[] data = GetBytes(new Uri(url), MaxImageBytes, "图片");

            if (!HasJpegMagic(data))
                throw new BingException("下载内容不是 JPEG（文件头不是 FF D8 FF）");

            string dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllBytes(destPath, data);

            return new DownloadResult
            {
                Resolution = resolution,
                Sha256 = ComputeSha256(data),
                Bytes = data.LongLength,
                Url = url
            };
        }

        public static bool HasJpegMagic(byte[] data)
        {
            return data != null
                   && data.Length >= 3
                   && data[0] == 0xFF
                   && data[1] == 0xD8
                   && data[2] == 0xFF;
        }

        public static string ComputeSha256(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash)
                    sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        // ---------------------------------------------------------------- transport

        private byte[] GetBytes(Uri uri, long maxBytes, string what)
        {
            Uri current = uri;

            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                if (!IsAllowedUri(current))
                    throw new BingException("拒绝访问非 Bing 地址: " + current);

                using (var request = new HttpRequestMessage(HttpMethod.Get, current))
                using (HttpResponseMessage response = _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
                           .GetAwaiter().GetResult())
                {
                    int code = (int)response.StatusCode;

                    if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                    {
                        Uri location = response.Headers.Location;
                        if (location == null)
                            throw new BingException(what + " 重定向缺少 Location");

                        Uri next = location.IsAbsoluteUri ? location : new Uri(current, location);

                        // Cross-host redirect is only allowed when the target is still a Bing host.
                        if (!IsAllowedUri(next))
                            throw new BingException(what + " 重定向到非 Bing 地址，已拒绝: " + next);

                        current = next;
                        continue;
                    }

                    if (code == 404)
                        throw new BingNotFoundException(current.ToString());

                    if (!response.IsSuccessStatusCode)
                        throw new BingException(what + " 请求失败，HTTP " + code);

                    long? declared = response.Content?.Headers?.ContentLength;
                    if (declared.HasValue && declared.Value > maxBytes)
                        throw new BingException(what + " 超过大小上限: " + declared.Value + " > " + maxBytes);

                    using (Stream stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (var ms = new MemoryStream())
                    {
                        var buffer = new byte[81920];
                        long total = 0;
                        int read;

                        // HttpClient.Timeout only covers the response headers when using
                        // ResponseHeadersRead, so the body read gets its own deadline.
                        var readDeadline = Stopwatch.StartNew();
                        TimeSpan readBudget = TimeSpan.FromSeconds(TimeoutSeconds);

                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            total += read;
                            if (total > maxBytes)
                                throw new BingException(what + " 超过大小上限: " + maxBytes + " 字节");
                            if (readDeadline.Elapsed > readBudget)
                                throw new BingException(what + " 读取超时（超过 " + TimeoutSeconds + " 秒）");

                            ms.Write(buffer, 0, read);
                        }

                        return ms.ToArray();
                    }
                }
            }

            throw new BingException(what + " 重定向次数过多");
        }

        public void Dispose()
        {
            if (_ownsHandler)
                _http.Dispose();
        }
    }

    internal sealed class BingNotFoundException : BingException
    {
        public BingNotFoundException(string url) : base("404 Not Found: " + url) { }
    }
}
