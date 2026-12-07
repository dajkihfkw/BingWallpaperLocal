# BingWallpaperLocal

**Windows 原生 Bing 每日壁纸程序** —— WinForms 单文件 exe，双击不弹控制台，普通用户即可运行。

[![License: GPL-3.0](https://img.shields.io/badge/License-GPL--3.0-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-lightgrey.svg)](#系统要求)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet-framework/net48)
[![Version](https://img.shields.io/badge/version-2.0-success.svg)](https://github.com/dajkihfkw/BingWallpaperLocal/releases)
[![Build](https://github.com/dajkihfkw/BingWallpaperLocal/actions/workflows/build-windows.yml/badge.svg)](https://github.com/dajkihfkw/BingWallpaperLocal/actions/workflows/build-windows.yml)

每天自动把 Bing 首页图设为桌面壁纸，支持在最近 8 天之间切换，运行时**不调用任何脚本宿主**
（无 PowerShell / VBS / wscript / csc / Add-Type），只访问 `www.bing.com`，无遥测、无自动更新。

---

## 📌 原项目声明（Original Project）

> **本项目是对 [star2000/BingWallpaper](https://github.com/star2000/BingWallpaper) 的独立重写（clean-room reimplementation），不是原项目的分支，也不是它的官方续作。**

| 项 | 内容 |
| --- | --- |
| **原项目** | [BingWallpaper](https://github.com/star2000/BingWallpaper) —— Windows 每日必应壁纸 |
| **原作者** | [star2000](https://github.com/star2000) |
| **原项目协议** | **GNU General Public License v3.0 (GPL-3.0)** |
| **原项目实现** | PowerShell 脚本 + Windows 任务计划程序 |
| **原项目任务名** | `\star2000\BingWallpaper` |

**本项目从原项目沿用的是什么**

- **功能目标**：每天自动把 Bing 每日图设为桌面壁纸
- **触发时刻**：每天 **00:00 UTC（北京时间 08:00）**，错过自动补跑
- **环境变量命名**：`WallpaperResolution`、`WallpaperEnSearch`、`WallpaperDaysAgo`、`WallpaperPath`
  —— 名称与语义保持一致，原项目用户的配置可直接沿用
- **任务命名习惯**：沿用「带命名空间」的写法，但使用本项目自己的名字 `BingWallpaperLocal`

**本项目没有复制的部分**

- **没有复制原项目任何源代码行**。原项目是 PowerShell，本项目是 C#，两者无可移植的代码结构。
- **不调用、不下载原项目的任何脚本或资源**。
- **只操作名为 `BingWallpaperLocal` 的计划任务**，绝不创建、修改或删除 `\star2000\BingWallpaper`。
  这一点由自检用例 `SelfTest.TestTaskNameIsolation` 强制保证，两个项目可以**同时安装、互不干扰**。

为什么重写而不是直接用原项目？两个原因：原项目依赖 PowerShell 脚本宿主（部分企业环境会被策略禁用，
也更容易触发安全软件告警），而且只能通过环境变量配置、没有界面。本项目改为原生 `WinExe` 程序并增加了中文 GUI。

👉 **完整的关系说明、兼容性对照表、商标声明与致谢名单见 [ATTRIBUTION.md](ATTRIBUTION.md)。**

---

## ✨ 功能特性

- **默认 UHD（4K 级别）** 画质，也可通过环境变量改成 `1920x1080` 等任意 Bing 支持的尺寸
- **最近 8 天可随意回看**：GUI 下拉切换，或命令行 `--index N`，上一张 / 下一张循环
- **运行时零脚本宿主**：不调用 PowerShell / VBS / wscript / csc / Add-Type，不做运行时编译
- **普通用户权限**：计划任务使用 `LeastPrivilege` + `InteractiveToken`，**不需要管理员**；
  检测到管理员 / 高权限会话时**主动拒绝安装**
- **单文件交付**：`.NET Framework 4.8` 为 Windows 10 / 11 自带，无需额外安装运行时
- **网络收敛**：只允许访问 `bing.com` 及其子域，拒绝 IP 字面量、userinfo 与非标准端口
- **无遥测、无自动更新、无远程代码**：程序不会自己联网下载新版本
- **可离线自检**：`--selftest` 覆盖 32 项断言，不联网、不安装、不改壁纸

---

## 🚀 快速开始

### 下载

从 [Releases](https://github.com/dajkihfkw/BingWallpaperLocal/releases) 下载
`BingWallpaperLocal-v2.0.zip`，解压得到 `BingWallpaperLocal.exe`。

也可以直接使用仓库内已构建好的产物：[`dist/BingWallpaperLocal.exe`](dist/BingWallpaperLocal.exe)
（SHA-256 见 [`dist/SHA256SUMS.txt`](dist/SHA256SUMS.txt)）。

### 安装

```powershell
.\BingWallpaperLocal.exe --install
```

安装做的事：

1. 如果自身不在 `%LOCALAPPDATA%\BingWallpaperLocal`，会把自己复制过去
2. 注册 / 更新计划任务 `BingWallpaperLocal`（重复安装只更新同一条，不产生重复任务）
3. 立即执行一次 `--daily` 下载当天壁纸

> 安装**不会**覆盖原版任务 `\star2000\BingWallpaper`。

### 卸载

```powershell
.\BingWallpaperLocal.exe --uninstall                    # 默认保留当前壁纸
.\BingWallpaperLocal.exe --uninstall --reset-wallpaper  # 同时恢复 Windows 默认壁纸
```

删除计划任务、安装目录中的 exe / `state.json` / `current.bmp` / `update.log` / `temp`。
如果 exe 正在运行，会安排进程退出后自删除（隐藏的 `cmd /c`，不闪控制台）。

### 系统要求

- Windows 10 / Windows 11（`.NET Framework 4.8` 已内置）
- 也可在 Windows 7 / 8.1 上运行，但需自行安装 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48)

---

## 🖱 图形界面

无参数双击即打开中文界面：

- 顶部状态：已安装 / 未安装、当前索引、分辨率、更新时间
- 上一张 / 下一张 / 今天 / **最近第 0–7 天**下拉 + 切换
- 安装 / 更新、卸载、打开目录、查看日志
- 默认 UHD；**手动切换只改当前壁纸，不影响每日任务**
- 切换时按钮禁用，完成后刷新状态；失败弹窗并提示日志路径
- 未安装时切换按钮禁用；关闭窗口时若正在操作会取消关闭并提示稍候

---

## ⌨ 命令行

| 参数 | 说明 |
| --- | --- |
| （无参数） | 打开 GUI |
| `--daily` | 每日更新，不显示 GUI；今天已成功过就退出 0 |
| `--switch` | 下一张（7 → 0 回绕） |
| `--previous` | 上一张（0 → 7 回绕） |
| `--index N` | 最近第 N 天（0 = 今天，7 = 7 天前），也支持 `--index=N` |
| `--install` | 安装 / 更新并立即更新一次 |
| `--uninstall [--reset-wallpaper]` | 卸载 |
| `--selftest` | 离线自检，输出 PASS / FAIL |
| `--help` | 用法（写入日志） |

退出码：成功 `0`，失败 `1`，参数错误 `2`。

---

## ⏰ 每日任务

任务名 `BingWallpaperLocal`，动作 `"%LOCALAPPDATA%\BingWallpaperLocal\BingWallpaperLocal.exe" --daily`，
工作目录 `%LOCALAPPDATA%\BingWallpaperLocal`，运行身份为当前用户（`InteractiveToken` + `LeastPrivilege`）。

**两个触发器**

1. 每天 **00:00 UTC**（北京时间 08:00）
2. **登录时**，延迟 `PT2M`（2 分钟）

**设置**

| 项 | 值 |
| --- | --- |
| `StartWhenAvailable` | `true` |
| `RunOnlyIfNetworkAvailable` | `false`（让程序自己重试，开机 Wi-Fi 没连上也不跳过） |
| `MultipleInstancesPolicy` | `IgnoreNew` |
| `ExecutionTimeLimit` | `PT10M` |
| `DisallowStartIfOnBatteries` | `false` |
| `StopIfGoingOnBatteries` | `false` |
| `WakeToRun` | `false` |

**`--daily` 逻辑**

1. 读 `state.json`；`lastDailyDate` 等于今天（本地日期）则退出 `0`
2. 否则最多重试 **5 分钟**（每 15 秒一次）等待 Bing 可用
3. 成功后设置当天 `idx=0` 的 UHD 图，写入 `lastDailyDate` / `index` / `resolution` / `urlbase` / `updatedAt`
4. 失败写日志并退出 `1`；下一个登录或次日 08:00 再试
5. **手动 `--switch` / `--previous` / `--index` 不更新 `lastDailyDate`**，避免手动切换导致每日任务被误跳过

任务通过生成合法的 Task Scheduler XML + `schtasks.exe /Create /XML` 注册，调用时
`CreateNoWindow=true`、`UseShellExecute=false`，安装过程不闪黑框。

实现细节（已对照官方 Schema 核对）：

- `<Command>` 是 `pathType`，**不加引号** —— Windows 自身导出的 XML 从不引用路径
- 触发器基类是严格 `xs:sequence`（`Enabled` → `StartBoundary` → …），
  `LogonTrigger` 的扩展顺序为 `UserId` → `Delay`，顺序错误会被 `schtasks` 直接拒绝
- `StartBoundary` 使用 `+00:00` 偏移，实现「跨时区同步」：无论本地时区如何，都固定在每天 00:00 UTC
- XML 以 **UTF-16 LE + BOM** 写出，声明 `encoding="UTF-16"` ——
  `schtasks` 只接受 ANSI 或 UTF-16 LE，**不接受 UTF-8**

---

## ⚙ 配置（环境变量）

与原项目**完全兼容**，并新增 `WallpaperMarket`：

| 变量 | 默认值 | 校验 |
| --- | --- | --- |
| `WallpaperResolution` | `UHD` | `^[A-Za-z0-9]{3,12}$` |
| `WallpaperMarket` | 系统区域 | `^[a-z]{2}-[A-Z]{2}$`（如 `zh-CN`） |
| `WallpaperEnSearch` | `0`（国内版） | 只接受 `0` / `1` |
| `WallpaperDaysAgo` | `0` | `0`–`7` |
| `WallpaperPath` | 空（不保存） | 本地绝对路径，拒绝 UNC |

```bat
setx "WallpaperResolution" "1920x1080"
```

无效值会被忽略并写入 WARN 日志，不会导致程序失败。

> 注意：`WallpaperResolution` 的默认值与原项目**不同** —— 原项目默认 `1920x1080`，本项目默认 `UHD`。
> 想保持原项目观感，显式设置 `setx "WallpaperResolution" "1920x1080"` 即可。

---

## 🌐 网络与图片

**元数据**

```
https://www.bing.com/HPImageArchive.aspx?format=js&idx={0-7}&n=1&mkt={market}&ensearch={0|1}
```

**图片**

```
https://www.bing.com{urlbase}_{resolution}.jpg
```

默认 `resolution=UHD`。如果 UHD 返回 404，会自动回退到 `1920x1080` 并写 WARN 日志，
状态中记录**实际**使用的分辨率。

### 安全设计

| 项 | 规则 |
| --- | --- |
| 协议 | 只允许 `https` |
| Host | 只允许 `bing.com`、`www.bing.com`、`*.bing.com`、`*.bing.net` |
| 拒绝 | 非 Bing host、IP 字面量、userinfo（如 `www.bing.com@evil.com`）、非标准端口 |
| 重定向 | 手动跟随（最多 3 跳），每一跳重新校验 host，跨域重定向直接拒绝 |
| `urlbase` | JSON 解析后必须匹配 `\A/th\?id=[A-Za-z0-9_.-]+\z`（用 `\z` 而非 `$`，防止尾随换行绕过） |
| 超时 | `HttpClient` 30 秒；响应体读取另有独立 30 秒截止 |
| 大小上限 | 元数据 1 MB；图片 50 MB |
| 尺寸上限 | 图片宽高不超过 8192 |
| 文件头 | 先校验 JPEG 文件头 `FF D8 FF`，再解码 |
| 临时文件 | 随机 GUID 名，放 `%LOCALAPPDATA%\BingWallpaperLocal\temp`，`finally` 中清理 |
| 壁纸设置 | 固定 `user32.dll` P/Invoke `SystemParametersInfo`，**不运行时编译 C#** |
| 路径 | `WallpaperPath` 只允许本地路径，不支持 UNC；目录模式保存为 `yyyy-MM-dd.jpg` |

`current.bmp` 保留在安装目录（多显示器需要），UHD 约 33 MB。

**不读取浏览器数据、不写 Run 键、不注册服务、不修改安全设置。**

---

## 🔨 从源码构建

### 方式一：`build.ps1`（推荐）

需要以下任一工具：Visual Studio 2022 / 2019（含 Build Tools）、或 .NET SDK。

```powershell
git clone https://github.com/dajkihfkw/BingWallpaperLocal.git
cd BingWallpaperLocal
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

脚本会依次尝试 `msbuild` → `dotnet build` → `csc.exe`，构建 Release 后：

1. 校验 PE 子系统必须为 **Windows GUI（2）**
2. 校验图标已嵌入（`.rsrc` 中须同时存在 `RT_ICON(3)` 与 `RT_GROUP_ICON(14)`）
3. 运行 `--selftest`
4. 生成 `dist\BingWallpaperLocal.exe`、`dist\BingWallpaperLocal-v2.0.zip`、`dist\SHA256SUMS.txt`

### 方式二：手动 `dotnet build`

```powershell
dotnet restore BingWallpaperLocal.sln
dotnet build BingWallpaperLocal.sln -c Release
# 产物：src\BingWallpaperLocal\bin\Release\net48\BingWallpaperLocal.exe
```

### 方式三：GitHub Actions

推送代码或手动触发 [`build-windows`](.github/workflows/build-windows.yml) workflow。
运行在 `windows-latest`，会构建、校验 PE 子系统、扫描源码与二进制确认无脚本宿主调用、
校验图标、运行 `--selftest`，最后上传 artifact。

---

## 🧪 自检

```powershell
.\BingWallpaperLocal.exe --selftest
```

**离线运行**：不联网、不安装、不改壁纸、不注册任务。使用临时目录 + mock HTTP + 本地生成的 JPEG fixture，
输出 `[PASS]` / `[FAIL]` 行，末尾 `RESULT: PASS`，报告同时写入 `%TEMP%\BingWallpaperLocal-selftest.txt`。

覆盖范围：host 校验、`urlbase` 校验、JSON 解析、next/previous/index 计算、state 读写与损坏降级、
JPEG 转 BMP、坏图片拒绝（非 JPEG / 截断 / 超 8192）、JPEG 魔数、SHA-256、
mock HTTP（正常下载 / UHD 404 回退 / 跨域重定向拒绝 / 元数据超限 / 图片超限）、
完整更新管线、手动切换不写 `lastDailyDate`、`--daily` 三种路径、
任务 XML（双触发器 / `LeastPrivilege` / `StartWhenAvailable` / 元素顺序 / 转义 / UTF-16 声明 / `Command` 无引号）、
**任务名隔离**（断言任务名不含 `star2000`）、源码与二进制中无脚本宿主调用、临时目录清理。

> ⚠️ **不要**在自检之外随意运行 `--install` / `--uninstall` / `--daily` —— 它们会真实修改系统。

---

## ✅ 验证状态（请阅读）

本项目已在**真实 Windows** 上通过 CI 验证 —— 见 GitHub Actions
[`build-windows` #47844084101](https://github.com/dajkihfkw/BingWallpaperLocal/actions/runs/47844084101)，
运行于 `windows-latest`，以下步骤全部 `success`：

| 步骤 | 结果 |
| --- | --- |
| `dotnet restore` / `dotnet build -c Release`（真实 Windows + MSBuild） | ✅ 编译通过 |
| 校验 PE 子系统为 **Windows GUI（2）**，非 Console | ✅ 通过 |
| 扫描源码与二进制，确认不含 `powershell` / `wscript` / `cscript` / `vbscript` / `Add-Type` / `csc.exe` | ✅ 通过 |
| 校验应用图标已嵌入（`RT_ICON(3)` + `RT_GROUP_ICON(14)`） | ✅ 通过 |
| 在真实 Windows 上运行 `--selftest`（32 项断言，离线） | ✅ **全部 PASS** |

> 初版曾在 Linux 环境中用 `.NET SDK` + `Microsoft.NETFramework.ReferenceAssemblies` 交叉编译，
> 并用 Mono 跑通自检；上面这些结论现在已在真实 Windows 上复现。

**仍未经自动化验证**（需要交互式桌面会话，CI 里跑不了）

- GUI 实际交互（窗口布局、高 DPI 表现、按钮状态流转）
- 计划任务的**真实**注册 / 删除（`schtasks` 需要登录用户会话）
- 壁纸设置（`SystemParametersInfo`）在多显示器下的实际效果
- UHD 实图**联网**下载与 404 回退（自检使用 mock HTTP，不联网）

如果你在真机上验证了这几项，**欢迎提交 Issue / PR 反馈结果**。

---

## 📁 目录结构

```
BingWallpaperLocal.sln
build.ps1                             Windows 本地构建脚本
.github/workflows/build-windows.yml   GitHub Actions（windows-latest）
ATTRIBUTION.md                        原项目声明、兼容性对照与致谢
LICENSE                               GPL-3.0
dist/                                 已构建的 v2.0 产物 + SHA256SUMS.txt
src/BingWallpaperLocal/
  BingWallpaperLocal.csproj           SDK-style，net48 / WinExe / UseWindowsForms
  Program.cs                          入口与命令行分发
  MainForm.cs                         中文 WinForms 界面
  BingClient.cs                       唯一的网络出口（host 白名单、urlbase 校验、大小上限）
  WallpaperService.cs                 JPEG 校验 → BMP 转换 → user32.dll P/Invoke 设置壁纸
  WallpaperUpdater.cs                 一次完整更新管线
  TaskService.cs                      任务 XML 生成 + schtasks 注册（无窗口）
  Installer.cs                        --install / --uninstall / 自删除
  DailyService.cs                     --daily 逻辑与 5 分钟重试
  StateStore.cs                       state.json 读写 + 索引计算
  Json.cs                             零依赖 JSON 解析器
  AppConfig.cs                        环境变量配置与校验
  AppPaths.cs                         安装目录与文件路径
  Logger.cs                           update.log
  ConsoleAttach.cs                    GUI 子系统下附加父控制台（仅用于 --selftest 输出）
  SelfTest.cs                         离线自检（mock HTTP + 本地 fixture）
  BingWallpaperLocal.ico              应用图标（256×256，嵌入 exe 的 Win32 资源）
```

---

## 📄 许可

本项目以 **[GNU General Public License v3.0](LICENSE)** 发布 —— 与原项目
[star2000/BingWallpaper](https://github.com/star2000/BingWallpaper) 使用**相同的协议**。

```
BingWallpaperLocal — Windows daily Bing wallpaper.
Copyright (C) 2025-2026 BingWallpaperLocal contributors
Original project: Copyright (C) star2000 — https://github.com/star2000/BingWallpaper (GPL-3.0)
```

这意味着你可以自由使用、修改、再分发本软件，但**再分发或发布衍生版本时必须同样以 GPL-3.0 开源并提供源码**。
完整条款见 [LICENSE](LICENSE)。

### 商标与图片来源

- **Bing** 是 **Microsoft Corporation** 的注册商标。本项目与 Microsoft **无任何关联**，
  未获其授权、背书或赞助。
- 壁纸图片的版权归 **Microsoft / Bing 及对应摄影师**所有。本项目仅下载并设置为桌面背景，
  不对图片主张任何权利。**请勿将下载的图片用于商业用途。**
- 原项目及其作者的权利与署名见 [ATTRIBUTION.md](ATTRIBUTION.md)。

---

## ⚠️ 免责声明

本软件按「现状」提供，不附带任何明示或暗示的担保。它会**注册计划任务**并**修改你的桌面壁纸**，
请在使用前阅读本文档并自行评估。作者不对因使用本软件造成的任何直接或间接损失负责。
