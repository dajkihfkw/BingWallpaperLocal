using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace BingWallpaperLocal
{
    /// <summary>
    /// Offline self test. No network, no installation, no wallpaper change, no scheduled task.
    /// Everything runs against a temporary directory and a mock HTTP handler.
    /// Prints PASS/FAIL lines and returns 0 (all passed) or 1 (any failure).
    /// </summary>
    internal static class SelfTest
    {
        private static readonly List<string> Lines = new List<string>();
        private static int _passed;
        private static int _failed;

        public static int Run()
        {
            // GUI subsystem binary: attach to the terminal that launched us so PASS/FAIL is visible.
            ConsoleAttach.AttachToParent(allocateIfMissing: false);

            string root = Path.Combine(Path.GetTempPath(), "bwl-selftest-" + Guid.NewGuid().ToString("N"));
            string savedInstallDir = null;

            try
            {
                Directory.CreateDirectory(root);
                AppPaths.OverrideInstallDir(root);
                AppPaths.EnsureInstallDir();

                var log = new Logger(AppPaths.LogFile);

                RunCase("host 校验：允许 Bing 域名", TestAllowedHosts);
                RunCase("host 校验：拒绝非 Bing / IP / userinfo / 非 https", TestRejectedHosts);
                RunCase("urlbase 校验", TestUrlbase);
                RunCase("JSON 解析：正常元数据", TestJsonParse);
                RunCase("JSON 解析：畸形输入被拒绝", TestJsonMalformed);
                RunCase("元数据解析：非法 urlbase 被拒绝", TestMetadataRejectsBadUrlbase);
                RunCase("next / previous / index 计算", TestIndexNavigation);
                RunCase("index 参数解析与范围校验", TestIndexParsing);
                RunCase("配置校验：market / resolution / 本地路径", TestConfigValidation);
                RunCase("state 读写往返", () => TestStateRoundTrip(log));
                RunCase("state 损坏文件降级为默认值", () => TestStateCorrupt(log));
                RunCase("JPEG 转 BMP（本地 fixture）", () => TestJpegToBmp(log));
                RunCase("坏图片被拒绝（非 JPEG / 截断 / 超尺寸）", () => TestBadImages(log));
                RunCase("JPEG 魔数校验", TestJpegMagic);
                RunCase("SHA-256 计算", TestSha256);
                RunCase("mock HTTP：元数据 + UHD 下载成功", () => TestMockDownload(log, "UHD", false));
                RunCase("mock HTTP：UHD 404 回退 1920x1080", () => TestMockDownload(log, "1920x1080", true));
                RunCase("mock HTTP：跨域重定向被拒绝", () => TestRedirectRejected(log));
                RunCase("mock HTTP：元数据超过 1MB 被拒绝", () => TestMetadataTooLarge(log));
                RunCase("mock HTTP：图片超过 50MB 被拒绝", () => TestImageTooLarge(log));
                RunCase("完整更新管线（mock HTTP，不应用壁纸）", () => TestFullPipeline(log));
                RunCase("手动切换不写 lastDailyDate", () => TestManualSwitchKeepsDailyDate(log));
                RunCase("--daily：今天已成功则不再下载", () => TestDailySkipsWhenDoneToday(log));
                RunCase("--daily：失败后重试，成功后退出 0", () => TestDailyRetriesThenSucceeds(log));
                RunCase("--daily：一直失败则退出 1", () => TestDailyGivesUp(log));
                RunCase("任务 XML：两个触发器", TestTaskXmlTriggers);
                RunCase("任务 XML：LeastPrivilege 与关键设置", TestTaskXmlSettings);
                RunCase("任务 XML：触发器元素顺序符合 schema", TestTaskXmlOrder);
                RunCase("任务 XML：XML 转义", TestTaskXmlEscaping);
                RunCase("任务名只使用 BingWallpaperLocal", TestTaskNameIsolation);
                RunCase("源码/二进制不含脚本宿主调用", () => TestNoScriptHost(log));
                RunCase("临时目录已清理", () => TestTempCleanup(log));
            }
            catch (Exception ex)
            {
                Fail("自检框架异常", ex.Message);
            }
            finally
            {
                AppPaths.OverrideInstallDir(savedInstallDir);
                TryDelete(root);
            }

            Lines.Add("----------------------------------------");
            Lines.Add(string.Format(CultureInfo.InvariantCulture,
                "RESULT: {0}  (PASS {1}, FAIL {2})", _failed == 0 ? "PASS" : "FAIL", _passed, _failed));

            string report = string.Join(Environment.NewLine, Lines);
            ConsoleAttach.WriteLine(report);

            try
            {
                string reportPath = Path.Combine(Path.GetTempPath(), "BingWallpaperLocal-selftest.txt");
                File.WriteAllText(reportPath, report, new UTF8Encoding(false));
                ConsoleAttach.WriteLine("报告已写入: " + reportPath);
            }
            catch
            {
                // ignore
            }

            return _failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ harness

        private static void RunCase(string name, Action action)
        {
            try
            {
                action();
                _passed++;
                Lines.Add("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Lines.Add("[FAIL] " + name + " -> " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void Fail(string name, string reason)
        {
            _failed++;
            Lines.Add("[FAIL] " + name + " -> " + reason);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static void AssertThrows<T>(Action action, string message) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }
            throw new InvalidOperationException(message);
        }

        // ------------------------------------------------------------------ host validation

        private static void TestAllowedHosts()
        {
            Assert(BingClient.IsAllowedHost("www.bing.com"), "www.bing.com 应被允许");
            Assert(BingClient.IsAllowedHost("bing.com"), "bing.com 应被允许");
            Assert(BingClient.IsAllowedHost("BING.COM"), "大小写不敏感");
            Assert(BingClient.IsAllowedHost("cn.bing.com"), "cn.bing.com 应被允许");
            Assert(BingClient.IsAllowedHost("www.bing.net"), "www.bing.net 应被允许");

            Assert(BingClient.IsAllowedUri(new Uri("https://www.bing.com/HPImageArchive.aspx?format=js")),
                "https www.bing.com 应被允许");
            Assert(BingClient.IsAllowedUri(new Uri("https://www.bing.com/th?id=OHR.abc_UHD.jpg")),
                "https 图片地址应被允许");
        }

        private static void TestRejectedHosts()
        {
            Assert(!BingClient.IsAllowedHost("evil.com"), "evil.com 必须被拒绝");
            Assert(!BingClient.IsAllowedHost("www.bing.com.evil.com"), "后缀伪装必须被拒绝");
            Assert(!BingClient.IsAllowedHost("bing.com.evil.net"), "后缀伪装必须被拒绝");
            Assert(!BingClient.IsAllowedHost("notbing.com"), "notbing.com 必须被拒绝");
            Assert(!BingClient.IsAllowedHost("1.2.3.4"), "IP 字面量必须被拒绝");
            Assert(!BingClient.IsAllowedHost(""), "空 host 必须被拒绝");
            Assert(!BingClient.IsAllowedHost(null), "null host 必须被拒绝");

            Assert(!BingClient.IsAllowedUri(new Uri("http://www.bing.com/x")), "http 必须被拒绝");
            Assert(!BingClient.IsAllowedUri(new Uri("https://evil.com/x")), "非 Bing host 必须被拒绝");
            Assert(!BingClient.IsAllowedUri(new Uri("https://www.bing.com@evil.com/x")), "userinfo 必须被拒绝");
            Assert(!BingClient.IsAllowedUri(new Uri("https://1.2.3.4/x")), "IP 字面量必须被拒绝");
            Assert(!BingClient.IsAllowedUri(new Uri("https://www.bing.com:8443/x")), "非标准端口必须被拒绝");
            Assert(!BingClient.IsAllowedUri(new Uri("ftp://www.bing.com/x")), "非 https 协议必须被拒绝");
            Assert(!BingClient.IsAllowedUri(null), "null uri 必须被拒绝");
        }

        // ------------------------------------------------------------------ urlbase

        private static void TestUrlbase()
        {
            Assert(BingClient.IsValidUrlbase("/th?id=OHR.TestImage_2024"), "正常 urlbase 应通过");
            Assert(BingClient.IsValidUrlbase("/th?id=abc"), "最简 urlbase 应通过");
            Assert(BingClient.IsValidUrlbase("/th?id=A.b-c_1"), "允许 . - _ 字符");

            Assert(!BingClient.IsValidUrlbase("/th?id="), "空 id 必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("/th?id=../etc/passwd"), "路径穿越必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("/th?id=a b"), "空格必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("/th?id=a/b"), "斜杠必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("th?id=abc"), "缺少前导斜杠必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("/th?id=abc&x=1"), "额外参数必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("//evil.com/th?id=abc"), "协议相对地址必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("https://www.bing.com/th?id=abc"), "绝对 URL 必须被拒绝");
            Assert(!BingClient.IsValidUrlbase("/th?id=abc\n"), "换行必须被拒绝");
            Assert(!BingClient.IsValidUrlbase(""), "空串必须被拒绝");
            Assert(!BingClient.IsValidUrlbase(null), "null 必须被拒绝");

            string url = BingClient.BuildImageUrl("/th?id=OHR.Test", "UHD");
            Assert(url == "https://www.bing.com/th?id=OHR.Test_UHD.jpg", "图片 URL 拼接错误: " + url);

            AssertThrows<BingException>(
                () => BingClient.BuildImageUrl("/th?id=../x", "UHD"),
                "非法 urlbase 必须抛异常");
        }

        // ------------------------------------------------------------------ JSON

        private static void TestJsonParse()
        {
            string json = "{\"images\":[{\"urlbase\":\"/th?id=OHR.Test_1\",\"copyright\":\"c\",\"title\":\"t\"}],\"tooltips\":{}}";
            BingMetadata meta = BingClient.ParseMetadata(json);
            Assert(meta.Urlbase == "/th?id=OHR.Test_1", "urlbase 解析错误");
            Assert(meta.Copyright == "c", "copyright 解析错误");
            Assert(meta.Title == "t", "title 解析错误");

            // Nested / escaped / unicode
            var root = Json.ParseObject("{\"a\":{\"b\":[1,2.5,true,null,\"x\\ny\\u4e2d\"]}}");
            var a = (Dictionary<string, object>)root["a"];
            var b = (List<object>)a["b"];
            Assert(b.Count == 5, "数组长度错误");
            Assert((double)b[0] == 1d, "整数解析错误");
            Assert((double)b[1] == 2.5d, "小数解析错误");
            Assert((bool)b[2], "布尔解析错误");
            Assert(b[3] == null, "null 解析错误");
            Assert((string)b[4] == "x\ny中", "转义解析错误: " + (string)b[4]);

            Assert(Json.GetInt(new Dictionary<string, object> { ["n"] = 3d }, "n") == 3, "GetInt 错误");
        }

        private static void TestJsonMalformed()
        {
            AssertThrows<JsonException>(() => Json.Parse("{"), "未闭合对象必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse("{\"a\":}"), "缺值必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse("{\"a\":1,}"), "尾逗号必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse("{'a':1}"), "单引号必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse("{\"a\":1} trailing"), "尾部多余内容必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse("[1,2"), "未闭合数组必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse("{\"a\":01x}"), "非法数字必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse("{\"a\":\"unterminated}"), "未闭合字符串必须被拒绝");
            AssertThrows<JsonException>(() => Json.Parse(null), "null 必须被拒绝");
        }

        private static void TestMetadataRejectsBadUrlbase()
        {
            AssertThrows<BingException>(
                () => BingClient.ParseMetadata("{\"images\":[{\"urlbase\":\"/th?id=../x\"}]}"),
                "非法 urlbase 必须被拒绝");

            AssertThrows<BingException>(
                () => BingClient.ParseMetadata("{\"images\":[]}"),
                "空 images 必须被拒绝");

            AssertThrows<BingException>(
                () => BingClient.ParseMetadata("{}"),
                "缺少 images 必须被拒绝");

            AssertThrows<BingException>(
                () => BingClient.ParseMetadata("not json"),
                "非 JSON 必须被拒绝");
        }

        // ------------------------------------------------------------------ index math

        private static void TestIndexNavigation()
        {
            Assert(IndexNavigator.Next(0) == 1, "next(0) 应为 1");
            Assert(IndexNavigator.Next(6) == 7, "next(6) 应为 7");
            Assert(IndexNavigator.Next(7) == 0, "next(7) 应回绕到 0");
            Assert(IndexNavigator.Previous(1) == 0, "previous(1) 应为 0");
            Assert(IndexNavigator.Previous(0) == 7, "previous(0) 应回绕到 7");
            Assert(IndexNavigator.Previous(7) == 6, "previous(7) 应为 6");

            Assert(IndexNavigator.IsValid(0), "0 应有效");
            Assert(IndexNavigator.IsValid(7), "7 应有效");
            Assert(!IndexNavigator.IsValid(-1), "-1 应无效");
            Assert(!IndexNavigator.IsValid(8), "8 应无效");

            // Out-of-range input degrades to 0 rather than throwing.
            Assert(IndexNavigator.Next(99) == 0, "越界 next 应回落到 0");
            Assert(IndexNavigator.Previous(-5) == 0, "越界 previous 应回落到 0");
        }

        private static void TestIndexParsing()
        {
            Assert(AppConfig.TryParseIndex("0", out int i0) && i0 == 0, "解析 0");
            Assert(AppConfig.TryParseIndex("7", out int i7) && i7 == 7, "解析 7");
            Assert(AppConfig.TryParseIndex(" 3 ", out int i3) && i3 == 3, "允许空格");
            Assert(!AppConfig.TryParseIndex("8", out _), "8 必须被拒绝");
            Assert(!AppConfig.TryParseIndex("-1", out _), "-1 必须被拒绝");
            Assert(!AppConfig.TryParseIndex("abc", out _), "非数字必须被拒绝");
            Assert(!AppConfig.TryParseIndex("", out _), "空串必须被拒绝");
            Assert(!AppConfig.TryParseIndex(null, out _), "null 必须被拒绝");
        }

        // ------------------------------------------------------------------ config

        private static void TestConfigValidation()
        {
            Assert(AppConfig.IsValidMarket("zh-CN"), "zh-CN 应有效");
            Assert(AppConfig.IsValidMarket("en-US"), "en-US 应有效");
            Assert(!AppConfig.IsValidMarket("zh"), "zh 应无效");
            Assert(!AppConfig.IsValidMarket("zh-cn"), "小写区域应无效");
            Assert(!AppConfig.IsValidMarket("ZH-CN"), "大写语言应无效");
            Assert(!AppConfig.IsValidMarket("zh-CN;drop"), "注入应无效");
            Assert(!AppConfig.IsValidMarket(""), "空串应无效");

            Assert(AppConfig.IsValidResolution("UHD"), "UHD 应有效");
            Assert(AppConfig.IsValidResolution("1920x1080"), "1920x1080 应有效");
            Assert(!AppConfig.IsValidResolution("1920;rm -rf"), "注入应无效");
            Assert(!AppConfig.IsValidResolution(""), "空串应无效");

            Assert(AppConfig.IsValidLocalPath(@"C:\Users\me\Pictures"), "本地路径应有效");
            Assert(!AppConfig.IsValidLocalPath(@"\\server\share\pic"), "UNC 必须被拒绝");
            Assert(!AppConfig.IsValidLocalPath(@"\\?\C:\pic"), "设备路径必须被拒绝");
            Assert(!AppConfig.IsValidLocalPath(@"relative\path"), "相对路径必须被拒绝");
            Assert(!AppConfig.IsValidLocalPath(""), "空串应无效");
            Assert(!AppConfig.IsValidLocalPath(null), "null 应无效");
        }

        // ------------------------------------------------------------------ state

        private static void TestStateRoundTrip(Logger log)
        {
            string path = Path.Combine(AppPaths.InstallDir, "state-test.json");
            var store = new StateStore(path, log);

            var state = new AppState
            {
                LastDailyDate = "2026-01-02",
                Index = 5,
                Resolution = "UHD",
                Urlbase = "/th?id=OHR.Test",
                UpdatedAt = "2026-01-02T08:00:00+08:00",
                Market = "zh-CN",
                Sha256 = "abc123"
            };

            store.Save(state);
            Assert(File.Exists(path), "state 文件应已写入");

            AppState loaded = store.Load();
            Assert(loaded.LastDailyDate == "2026-01-02", "lastDailyDate 往返失败");
            Assert(loaded.Index == 5, "index 往返失败");
            Assert(loaded.Resolution == "UHD", "resolution 往返失败");
            Assert(loaded.Urlbase == "/th?id=OHR.Test", "urlbase 往返失败");
            Assert(loaded.Market == "zh-CN", "market 往返失败");
            Assert(loaded.Sha256 == "abc123", "sha256 往返失败");

            Assert(!File.Exists(path + ".tmp"), "临时文件应已清理");

            TryDelete(path);
        }

        private static void TestStateCorrupt(Logger log)
        {
            string path = Path.Combine(AppPaths.InstallDir, "state-corrupt.json");
            File.WriteAllText(path, "{ this is not json", new UTF8Encoding(false));

            var store = new StateStore(path, log);
            AppState loaded = store.Load();

            Assert(loaded.Index == 0, "损坏文件应降级为默认 index 0");
            Assert(loaded.LastDailyDate == "", "损坏文件应降级为空日期");

            // Out-of-range index in a valid file is clamped.
            File.WriteAllText(path, "{\"index\":99,\"lastDailyDate\":\"2026-01-01\"}", new UTF8Encoding(false));
            loaded = store.Load();
            Assert(loaded.Index == 0, "越界 index 应被修正为 0");

            TryDelete(path);
        }

        // ------------------------------------------------------------------ images

        private static void TestJpegToBmp(Logger log)
        {
            string jpeg = Path.Combine(AppPaths.TempDir, "fixture.jpg");
            string bmp = Path.Combine(AppPaths.TempDir, "fixture.bmp");

            WriteFixtureJpeg(jpeg, 320, 180);

            ImageInfo info = WallpaperService.ConvertJpegToBmp(jpeg, bmp);

            Assert(info.Width == 320 && info.Height == 180, "尺寸应为 320x180，实际 " + info.Width + "x" + info.Height);
            Assert(File.Exists(bmp), "BMP 应已生成");
            Assert(info.BmpBytes > 0, "BMP 大小应大于 0");

            byte[] header = new byte[2];
            using (var fs = File.OpenRead(bmp))
            {
                fs.Read(header, 0, 2);
            }
            Assert(header[0] == (byte)'B' && header[1] == (byte)'M', "BMP 文件头应为 BM");

            TryDelete(jpeg);
            TryDelete(bmp);
        }

        private static void TestBadImages(Logger log)
        {
            string target = Path.Combine(AppPaths.TempDir, "out.bmp");

            // 1) Not a JPEG at all.
            string notJpeg = Path.Combine(AppPaths.TempDir, "notjpeg.jpg");
            File.WriteAllBytes(notJpeg, Encoding.ASCII.GetBytes("this is definitely not a jpeg file"));
            AssertThrows<WallpaperException>(
                () => WallpaperService.ConvertJpegToBmp(notJpeg, target),
                "非 JPEG 必须被拒绝");

            // 2) Valid magic but garbage body.
            string truncated = Path.Combine(AppPaths.TempDir, "truncated.jpg");
            var fake = new byte[64];
            fake[0] = 0xFF; fake[1] = 0xD8; fake[2] = 0xFF;
            File.WriteAllBytes(truncated, fake);
            AssertThrows<WallpaperException>(
                () => WallpaperService.ConvertJpegToBmp(truncated, target),
                "截断/损坏 JPEG 必须被拒绝");

            // 3) Missing file.
            AssertThrows<WallpaperException>(
                () => WallpaperService.ConvertJpegToBmp(Path.Combine(AppPaths.TempDir, "missing.jpg"), target),
                "不存在的文件必须被拒绝");

            // 4) Over the 8192 dimension cap.
            string huge = Path.Combine(AppPaths.TempDir, "huge.jpg");
            WriteFixtureJpeg(huge, 9000, 8);
            AssertThrows<WallpaperException>(
                () => WallpaperService.ConvertJpegToBmp(huge, target),
                "超过 8192 的图片必须被拒绝");

            TryDelete(notJpeg);
            TryDelete(truncated);
            TryDelete(huge);
            TryDelete(target);
        }

        private static void TestJpegMagic()
        {
            Assert(BingClient.HasJpegMagic(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }), "标准 JPEG 头应通过");
            Assert(!BingClient.HasJpegMagic(new byte[] { 0xFF, 0xD8 }), "过短应被拒绝");
            Assert(!BingClient.HasJpegMagic(new byte[] { 0x89, 0x50, 0x4E, 0x47 }), "PNG 头应被拒绝");
            Assert(!BingClient.HasJpegMagic(null), "null 应被拒绝");
        }

        private static void TestSha256()
        {
            // Known vector: SHA-256("abc")
            string hash = BingClient.ComputeSha256(Encoding.ASCII.GetBytes("abc"));
            Assert(hash == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                "SHA-256(abc) 计算错误: " + hash);
        }

        // ------------------------------------------------------------------ mock HTTP

        private static void TestMockDownload(Logger log, string expectedResolution, bool uhd404)
        {
            using (var handler = new MockHandler(uhd404))
            using (var client = new BingClient(log, handler))
            {
                BingMetadata meta = client.GetMetadata(0, "zh-CN", 0);
                Assert(meta.Urlbase == MockHandler.Urlbase, "mock 元数据 urlbase 错误");

                string dest = Path.Combine(AppPaths.TempDir, "download-" + Guid.NewGuid().ToString("N") + ".jpg");
                DownloadResult result = client.DownloadImage(meta.Urlbase, "UHD", dest);

                Assert(result.Resolution == expectedResolution,
                    "分辨率应为 " + expectedResolution + "，实际 " + result.Resolution);
                Assert(File.Exists(dest), "下载文件应存在");
                Assert(result.Bytes > 0, "字节数应大于 0");
                Assert(result.Sha256.Length == 64, "sha256 长度应为 64");
                Assert(BingClient.HasJpegMagic(File.ReadAllBytes(dest)), "下载内容应为 JPEG");

                if (uhd404)
                    Assert(handler.SawFallbackRequest, "应观察到回退请求");

                TryDelete(dest);
            }
        }

        private static void TestRedirectRejected(Logger log)
        {
            using (var handler = new MockHandler(false) { RedirectToEvil = true })
            using (var client = new BingClient(log, handler))
            {
                AssertThrows<BingException>(
                    () => client.GetMetadata(0, "zh-CN", 0),
                    "跨域重定向必须被拒绝");
            }
        }

        private static void TestMetadataTooLarge(Logger log)
        {
            using (var handler = new MockHandler(false) { OversizeMetadata = true })
            using (var client = new BingClient(log, handler))
            {
                AssertThrows<BingException>(
                    () => client.GetMetadata(0, "zh-CN", 0),
                    "超过 1MB 的元数据必须被拒绝");
            }
        }

        private static void TestImageTooLarge(Logger log)
        {
            using (var handler = new MockHandler(false) { OversizeImage = true })
            using (var client = new BingClient(log, handler))
            {
                BingMetadata meta = client.GetMetadata(0, "zh-CN", 0);
                string dest = Path.Combine(AppPaths.TempDir, "toobig.jpg");

                AssertThrows<BingException>(
                    () => client.DownloadImage(meta.Urlbase, "UHD", dest),
                    "超过 50MB 的图片必须被拒绝");

                TryDelete(dest);
            }
        }

        // ------------------------------------------------------------------ pipeline

        private static void TestFullPipeline(Logger log)
        {
            var config = new AppConfig();
            var state = new StateStore(AppPaths.StateFile, log);

            using (var handler = new MockHandler(false))
            {
                // applyWallpaper: false — the self test must never change the real wallpaper.
                var updater = new WallpaperUpdater(config, log, state, handler, applyWallpaper: false);
                UpdateResult result = updater.Apply(0, markDaily: true);

                Assert(result.Success, "管线应成功: " + result.Message);
                Assert(result.Resolution == "UHD", "默认分辨率应为 UHD");
                Assert(File.Exists(AppPaths.CurrentBmp), "current.bmp 应存在");

                AppState saved = state.Load();
                Assert(saved.Index == 0, "state.index 应为 0");
                Assert(saved.Resolution == "UHD", "state.resolution 应为 UHD");
                Assert(saved.LastDailyDate == StateStore.TodayString(DateTime.Now), "lastDailyDate 应为今天");
                Assert(saved.Sha256.Length == 64, "state.sha256 应已记录");
                Assert(saved.Urlbase == MockHandler.Urlbase, "state.urlbase 应已记录");
            }

            TryDelete(AppPaths.CurrentBmp);
            TryDelete(AppPaths.StateFile);
        }

        private static void TestManualSwitchKeepsDailyDate(Logger log)
        {
            var config = new AppConfig();
            var state = new StateStore(AppPaths.StateFile, log);

            state.Save(new AppState
            {
                LastDailyDate = "2020-01-01",
                Index = 0
            });

            using (var handler = new MockHandler(false))
            {
                var updater = new WallpaperUpdater(config, log, state, handler, applyWallpaper: false);
                UpdateResult result = updater.Apply(3, markDaily: false);

                Assert(result.Success, "手动切换应成功: " + result.Message);
            }

            AppState saved = state.Load();
            Assert(saved.Index == 3, "index 应更新为 3");
            Assert(saved.LastDailyDate == "2020-01-01",
                "手动切换不得修改 lastDailyDate，实际 " + saved.LastDailyDate);

            TryDelete(AppPaths.CurrentBmp);
            TryDelete(AppPaths.StateFile);
        }

        // ------------------------------------------------------------------ daily logic

        private static void TestDailySkipsWhenDoneToday(Logger log)
        {
            var state = new StateStore(AppPaths.StateFile, log);
            state.Save(new AppState
            {
                LastDailyDate = StateStore.TodayString(DateTime.Now),
                Index = 0
            });

            int calls = 0;
            DailyService.ApplyOverride = () =>
            {
                calls++;
                return new UpdateResult { Success = true };
            };

            try
            {
                int exit = DailyService.Run(log, new AppConfig());
                Assert(exit == 0, "今天已完成时应退出 0，实际 " + exit);
                Assert(calls == 0, "今天已完成时不应再下载，实际调用 " + calls + " 次");
            }
            finally
            {
                DailyService.ResetTestSeams();
                TryDelete(AppPaths.StateFile);
            }
        }

        private static void TestDailyRetriesThenSucceeds(Logger log)
        {
            TryDelete(AppPaths.StateFile);

            // Keep the self test fast: shrink the 5 min / 15 s production values.
            DailyService.RetryWindow = TimeSpan.FromSeconds(2);
            DailyService.RetryInterval = TimeSpan.FromMilliseconds(20);

            int calls = 0;
            DailyService.ApplyOverride = () =>
            {
                calls++;
                return new UpdateResult
                {
                    Success = calls >= 3,
                    Message = calls >= 3 ? "ok" : "模拟网络不可用"
                };
            };

            try
            {
                int exit = DailyService.Run(log, new AppConfig());
                Assert(exit == 0, "重试后成功应退出 0，实际 " + exit);
                Assert(calls == 3, "应在第 3 次成功，实际调用 " + calls + " 次");
            }
            finally
            {
                DailyService.ResetTestSeams();
                TryDelete(AppPaths.StateFile);
            }
        }

        private static void TestDailyGivesUp(Logger log)
        {
            TryDelete(AppPaths.StateFile);

            DailyService.RetryWindow = TimeSpan.FromMilliseconds(100);
            DailyService.RetryInterval = TimeSpan.FromMilliseconds(20);

            int calls = 0;
            DailyService.ApplyOverride = () =>
            {
                calls++;
                return new UpdateResult { Success = false, Message = "模拟持续失败" };
            };

            try
            {
                int exit = DailyService.Run(log, new AppConfig());
                Assert(exit == 1, "持续失败应退出 1，实际 " + exit);
                Assert(calls >= 1, "至少应尝试一次");
            }
            finally
            {
                DailyService.ResetTestSeams();
                TryDelete(AppPaths.StateFile);
            }
        }

        // ------------------------------------------------------------------ task XML
        private static void TestTaskXmlTriggers()
        {
            XDocument doc = ParseTaskXml();

            XNamespace ns = TaskService.Namespace;
            List<XElement> triggers = new List<XElement>();
            foreach (XElement t in doc.Root.Element(ns + "Triggers").Elements())
                triggers.Add(t);

            Assert(triggers.Count == 2, "应有两个触发器，实际 " + triggers.Count);

            XElement calendar = doc.Root.Element(ns + "Triggers").Element(ns + "CalendarTrigger");
            Assert(calendar != null, "应存在 CalendarTrigger");
            Assert(calendar.Element(ns + "ScheduleByDay") != null, "应存在 ScheduleByDay");
            Assert(calendar.Element(ns + "ScheduleByDay").Element(ns + "DaysInterval").Value == "1",
                "DaysInterval 应为 1");

            string boundary = calendar.Element(ns + "StartBoundary").Value;
            Assert(boundary.Contains("T00:00:00"), "每日触发器应为 00:00 UTC，实际 " + boundary);

            XElement logon = doc.Root.Element(ns + "Triggers").Element(ns + "LogonTrigger");
            Assert(logon != null, "应存在 LogonTrigger");
            Assert(logon.Element(ns + "Delay").Value == "PT2M", "登录延迟应为 PT2M");
            Assert(logon.Element(ns + "UserId") != null, "登录触发器应指定 UserId");
        }

        private static void TestTaskXmlSettings()
        {
            XDocument doc = ParseTaskXml();
            XNamespace ns = TaskService.Namespace;

            XElement principal = doc.Root.Element(ns + "Principals").Element(ns + "Principal");
            Assert(principal != null, "应存在 Principal");
            Assert(principal.Element(ns + "RunLevel").Value == "LeastPrivilege", "RunLevel 应为 LeastPrivilege");
            Assert(principal.Element(ns + "LogonType").Value == "InteractiveToken", "LogonType 应为 InteractiveToken");

            XElement settings = doc.Root.Element(ns + "Settings");
            Assert(settings.Element(ns + "StartWhenAvailable").Value == "true", "StartWhenAvailable 应为 true");
            Assert(settings.Element(ns + "RunOnlyIfNetworkAvailable").Value == "false",
                "RunOnlyIfNetworkAvailable 应为 false");
            Assert(settings.Element(ns + "MultipleInstancesPolicy").Value == "IgnoreNew",
                "MultipleInstancesPolicy 应为 IgnoreNew");
            Assert(settings.Element(ns + "ExecutionTimeLimit").Value == "PT10M", "ExecutionTimeLimit 应为 PT10M");
            Assert(settings.Element(ns + "DisallowStartIfOnBatteries").Value == "false",
                "DisallowStartIfOnBatteries 应为 false");
            Assert(settings.Element(ns + "StopIfGoingOnBatteries").Value == "false",
                "StopIfGoingOnBatteries 应为 false");
            Assert(settings.Element(ns + "WakeToRun").Value == "false", "WakeToRun 应为 false");
            Assert(settings.Element(ns + "Hidden").Value == "false", "Hidden 应为 false");

            XElement exec = doc.Root.Element(ns + "Actions").Element(ns + "Exec");
            Assert(exec != null, "应存在 Exec 动作");
            Assert(exec.Element(ns + "Arguments").Value == "--daily", "参数应为 --daily");
            Assert(exec.Element(ns + "Command").Value.Contains("BingWallpaperLocal.exe"), "命令应指向本程序");
            Assert(exec.Element(ns + "WorkingDirectory").Value.Contains("BingWallpaperLocal"), "工作目录应正确");

            // Command is a pathType: quotes would become part of the path.
            Assert(!exec.Element(ns + "Command").Value.Contains("\""), "Command 不应带引号");

            // schtasks only accepts ANSI or UTF-16 LE with BOM, and the declaration must say UTF-16.
            string xml = ParseTaskXmlString();
            Assert(xml.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-16\"?>", StringComparison.Ordinal),
                "XML 声明必须为 UTF-16（schtasks 不接受 UTF-8）");
        }

        private static void TestTaskXmlOrder()
        {
            // triggerBaseType is an xs:sequence; a wrong order makes schtasks reject the file.
            XDocument doc = ParseTaskXml();
            XNamespace ns = TaskService.Namespace;

            foreach (XElement trigger in doc.Root.Element(ns + "Triggers").Elements())
            {
                List<string> names = new List<string>();
                foreach (XElement child in trigger.Elements())
                    names.Add(child.Name.LocalName);

                int enabled = names.IndexOf("Enabled");
                int start = names.IndexOf("StartBoundary");
                if (start >= 0 && enabled >= 0)
                    Assert(enabled < start, trigger.Name.LocalName + ": Enabled 必须在 StartBoundary 之前");

                int userId = names.IndexOf("UserId");
                int delay = names.IndexOf("Delay");
                if (userId >= 0 && delay >= 0)
                    Assert(userId < delay, "LogonTrigger: UserId 必须在 Delay 之前");
            }
        }

        private static void TestTaskXmlEscaping()
        {
            string xml = TaskService.BuildTaskXml(@"CONTOSO\user", @"C:\a&b<c>\BingWallpaperLocal.exe", @"C:\a&b<c>");
            XDocument doc = XDocument.Parse(xml);   // throws if escaping is wrong
            XNamespace ns = TaskService.Namespace;

            string command = doc.Root.Element(ns + "Actions").Element(ns + "Exec").Element(ns + "Command").Value;
            Assert(command.Contains("a&b<c>"), "XML 转义后应还原出原始字符: " + command);
        }

        private static void TestTaskNameIsolation()
        {
            Assert(TaskService.TaskName == "BingWallpaperLocal", "任务名必须为 BingWallpaperLocal");
            Assert(TaskService.TaskName.IndexOf("star2000", StringComparison.OrdinalIgnoreCase) < 0,
                "不得涉及原版任务");
        }

        private static string ParseTaskXmlString()
        {
            return TaskService.BuildTaskXml(
                @"CONTOSO\user",
                @"C:\Users\me\AppData\Local\BingWallpaperLocal\BingWallpaperLocal.exe",
                @"C:\Users\me\AppData\Local\BingWallpaperLocal");
        }

        private static XDocument ParseTaskXml()
        {
            return XDocument.Parse(ParseTaskXmlString());
        }

        // ------------------------------------------------------------------ static scan

        private static void TestNoScriptHost(Logger log)
        {
            // The tokens are assembled from fragments on purpose: a literal here would be
            // compiled into this binary and make the scan below always fail on itself.
            string[] parts =
            {
                "power", "shell",
                "w", "script",
                "c", "script",
                "vb", "script",
                "Add", "-", "Type",
                "csc", ".exe"
            };

            string[] forbidden =
            {
                parts[0] + parts[1],
                parts[2] + parts[3],
                parts[4] + parts[5],
                parts[6] + parts[7],
                parts[8] + parts[9] + parts[10],
                parts[11] + parts[12]
            };

            string root = FindRepoRoot();
            var offenders = new List<string>();

            if (root != null)
            {
                string srcDir = Path.Combine(root, "src");
                if (Directory.Exists(srcDir))
                {
                    foreach (string file in Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories))
                    {
                        string text = File.ReadAllText(file, Encoding.UTF8);
                        foreach (string token in forbidden)
                        {
                            if (text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                                offenders.Add(Path.GetFileName(file) + " 含有 " + token);
                        }
                    }
                }
            }

            // Also scan the produced binary (runtime strings).
            try
            {
                string exe = AppPaths.CurrentExePath;
                if (File.Exists(exe))
                {
                    byte[] bytes = File.ReadAllBytes(exe);
                    string ascii = Encoding.ASCII.GetString(bytes);
                    string unicode = Encoding.Unicode.GetString(bytes);

                    foreach (string token in forbidden)
                    {
                        if (ascii.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0
                            || unicode.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            offenders.Add("二进制含有 " + token);
                        }
                    }
                }
            }
            catch
            {
                // ignore: binary scan is best effort
            }

            Assert(offenders.Count == 0, "发现脚本宿主调用: " + string.Join("; ", offenders));
        }

        private static string FindRepoRoot()
        {
            try
            {
                string dir = Path.GetDirectoryName(AppPaths.CurrentExePath);
                for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
                {
                    if (Directory.Exists(Path.Combine(dir, "src"))
                        && Directory.Exists(Path.Combine(dir, ".github")))
                    {
                        return dir;
                    }
                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch
            {
                // ignore
            }
            return null;
        }

        private static void TestTempCleanup(Logger log)
        {
            string[] leftovers = Directory.GetFiles(AppPaths.TempDir, "*.jpg");
            Assert(leftovers.Length == 0, "临时目录不应残留 JPG: " + string.Join(", ", leftovers));
        }

        // ------------------------------------------------------------------ helpers

        private static void WriteFixtureJpeg(string path, int width, int height)
        {
            using (var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(40, 90, 160));

                // A few shapes so the JPEG is not a flat colour.
                using (var pen = new Pen(Color.White, 3))
                {
                    g.DrawRectangle(pen, 4, 4, Math.Max(1, width / 2), Math.Max(1, height / 2));
                    g.DrawLine(pen, 0, 0, width - 1, height - 1);
                }

                bmp.Save(path, ImageFormat.Jpeg);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                else if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch
            {
                // ignore
            }
        }

        /// <summary>
        /// Fully offline HTTP handler. Serves a canned metadata document and a generated JPEG,
        /// and can simulate 404 / redirect / oversize responses.
        /// </summary>
        private sealed class MockHandler : HttpMessageHandler
        {
            public const string Urlbase = "/th?id=OHR.SelfTest_2024";

            private readonly bool _uhd404;

            public bool RedirectToEvil { get; set; }
            public bool OversizeMetadata { get; set; }
            public bool OversizeImage { get; set; }
            public bool SawFallbackRequest { get; private set; }

            private static readonly byte[] JpegBytes = BuildJpeg();

            public MockHandler(bool uhd404)
            {
                _uhd404 = uhd404;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string url = request.RequestUri.ToString();

                if (RedirectToEvil)
                {
                    var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                    redirect.Headers.Location = new Uri("https://evil.com/payload.jpg");
                    return Task.FromResult(redirect);
                }

                if (url.IndexOf("HPImageArchive", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (OversizeMetadata)
                    {
                        var big = new byte[BingClient.MaxMetadataBytes + 1024];
                        for (int i = 0; i < big.Length; i++) big[i] = (byte)'a';
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new ByteArrayContent(big)
                        });
                    }

                    string json = "{\"images\":[{\"urlbase\":\"" + Urlbase
                                  + "\",\"copyright\":\"self test\",\"title\":\"self test\"}]}";
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(Encoding.UTF8.GetBytes(json))
                    });
                }

                // Image request.
                if (OversizeImage)
                {
                    var oversized = new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(new byte[1024])
                    };
                    oversized.Content.Headers.ContentLength = BingClient.MaxImageBytes + 1;
                    return Task.FromResult(oversized);
                }

                if (_uhd404 && url.EndsWith("_UHD.jpg", StringComparison.OrdinalIgnoreCase))
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

                if (url.EndsWith("_1920x1080.jpg", StringComparison.OrdinalIgnoreCase))
                    SawFallbackRequest = true;

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(JpegBytes)
                });
            }

            private static byte[] BuildJpeg()
            {
                using (var bmp = new Bitmap(64, 36, PixelFormat.Format24bppRgb))
                using (var g = Graphics.FromImage(bmp))
                using (var ms = new MemoryStream())
                {
                    g.Clear(Color.SteelBlue);
                    bmp.Save(ms, ImageFormat.Jpeg);
                    return ms.ToArray();
                }
            }
        }
    }
}
