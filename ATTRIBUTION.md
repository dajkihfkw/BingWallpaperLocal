# 原项目与致谢 / Attribution & Prior Work

BingWallpaperLocal **不是从零发明的想法**。在动手写代码之前，作者参照、并明确致敬下面这个项目。
本文档把关系写清楚，避免任何人误以为这是「全新原创」或「原项目的官方版本」。

---

## 一、原项目（Original Project）

| 项 | 内容 |
| --- | --- |
| **项目名称** | BingWallpaper —— Windows 每日必应壁纸 |
| **作者** | [star2000](https://github.com/star2000) |
| **仓库** | <https://github.com/star2000/BingWallpaper> |
| **开源协议** | **GNU General Public License v3.0 (GPL-3.0)** |
| **实现语言** | PowerShell（`install.ps1` / `uninstall.ps1` / `BingWallpaper.ps1`） |
| **首次发布** | 2019-08-31 |
| **计划任务名** | `\star2000\BingWallpaper` |
| **系统要求** | 最低 Windows 7 / Windows Server 2008 |

### 原项目做了什么

原项目用纯 PowerShell 脚本实现「每天自动把必应首页图设为桌面壁纸」：

- 依赖 **Windows 任务计划程序**，任务名为 `\star2000\BingWallpaper`
- 每天 **00:00 UTC（北京时间 08:00）** 触发；错过（关机 / 未联网）时自动顺延
- 通过**环境变量**配置行为：
  - `WallpaperResolution` —— 分辨率，默认 `1920x1080`，可选 `UHD` 等
  - `WallpaperEnSearch` —— 国际版 / 国内版，`0` / `1`
  - `WallpaperDaysAgo` —— 取几天前的图，`0`–`7`
  - `WallpaperPath` —— 额外保存一份到指定目录
- 手动刷新：`schtasks /Run /TN "\star2000\BingWallpaper"`

它的优点很明显：**零依赖、单脚本、透明可读**。这也是它被广泛使用的原因。

---

## 二、本项目与原项目的关系（Relationship）

**本项目 BingWallpaperLocal 是对原项目的「同目标、独立重写」（clean-room reimplementation），不是原项目的分支，也不是它的官方续作。**

### 2.1 明确继承的部分

| 继承项 | 说明 |
| --- | --- |
| **功能目标** | 每天自动把 Bing 每日图设为 Windows 桌面壁纸，并支持按天回看 |
| **触发时刻** | 与原项目一致：每天 **00:00 UTC / 北京时间 08:00**，错过自动补跑 |
| **环境变量命名** | `WallpaperResolution`、`WallpaperEnSearch`、`WallpaperDaysAgo`、`WallpaperPath` —— **名称与语义保持一致**，这样原项目用户的配置可以直接沿用 |
| **计划任务命名习惯** | 原项目使用带命名空间的 `\star2000\BingWallpaper`。本项目沿用「带命名空间」这一习惯，但使用**自己的**名字 `BingWallpaperLocal`，**不占用、不覆盖、不删除**原任务 |

### 2.2 明确未复制的部分

- **没有复制原项目的任何源代码行**。原项目是 PowerShell，本项目是 C#（.NET Framework 4.8 / WinForms），两者无可移植的代码结构。
- 没有调用、下载或依赖原项目的任何脚本、安装器、CDN 资源。
- 安装 / 卸载**只操作名为 `BingWallpaperLocal` 的那一条计划任务**。
  代码里有断言与自检用例专门保证这一点（`SelfTest.TestTaskNameIsolation`）：
  即使系统里同时装着原项目，两者也互不干扰。

### 2.3 为什么要重写而不直接用原项目

原作者的两个设计目标（透明、零依赖）非常合理。重写只为了解决两方面实际遇到的不便：

1. **原项目依赖 PowerShell / VBS 脚本宿主。** 部分企业环境、或被安全策略收紧的个人机器上，
   脚本执行策略、`wscript`、`powershell.exe` 可能被禁用；任务计划里跑脚本也更容易触发安全软件告警。
   本项目改为**原生 Windows GUI 程序（`WinExe`）**，运行时不调用任何脚本宿主。
2. **原项目只能通过环境变量配置，没有界面。** 本项目增加了中文 WinForms 界面，
   可以可视化地在**最近 8 天**之间切换，不必再开命令行。

### 2.4 兼容性与差异

| 维度 | 原项目 star2000/BingWallpaper | 本项目 BingWallpaperLocal |
| --- | --- | --- |
| 语言 / 运行时 | PowerShell 5.1+ | C# / .NET Framework 4.8（Win10/11 自带） |
| 交付形态 | 脚本 | 单文件 `BingWallpaperLocal.exe` |
| 界面 | 无（纯命令行/环境变量） | 中文 GUI + 命令行参数 |
| 计划任务名 | `\star2000\BingWallpaper` | `BingWallpaperLocal`（**互不影响**） |
| 默认分辨率 | `1920x1080` | **`UHD`**（可通过环境变量改回 `1920x1080`） |
| 环境变量 | 4 个 | 原 4 个 **全兼容** + 新增 `WallpaperMarket`（Bing 市场，如 `zh-CN`） |
| 按天切换 | 仅环境变量 `WallpaperDaysAgo` | GUI 下拉 + `--index N` 命令行 |
| 权限 | 普通用户 | 普通用户（检测到管理员会话会拒绝安装） |
| 许可 | **GPL-3.0** | **GPL-3.0** |

> 如果你正在使用原项目并想迁移：本项目**不会卸载或改动原项目**。
> 需要先自行按原项目文档卸载，再安装本项目，避免两条任务同时抢着改壁纸。

---

## 三、许可协议（License）

本项目以 **GNU General Public License v3.0（GPL-3.0）** 发布，与原项目使用的协议一致。
完整条款见仓库根目录的 [LICENSE](LICENSE)。

选 GPL-3.0 的理由：

1. **与原项目保持一致** —— 本项目的存在直接得益于原项目确立的工作方式（每日一次、环境变量配置、
   任务名隔离），在相同的协议下发布是对原作者工作最清晰的尊重。
2. **保证持续开源** —— 任何再分发或衍生版本都必须同样开源，用户能一直拿到可审计的源码，
   这对一个会**每天自动改你桌面壁纸、还会注册计划任务**的工具尤其重要。

**Copyright (C) 2025-2026 BingWallpaperLocal contributors**
**Original project: Copyright (C) star2000 and BingWallpaper contributors — GPL-3.0**

---

## 四、商标与外部服务（Trademarks & Third-party services）

- **Bing** 是 **Microsoft Corporation** 的注册商标。本项目与 Microsoft 无任何关联，
  未获 Microsoft 授权、背书或赞助，仅调用 Bing 公开的 `HPImageArchive` 接口获取每日图片。
- 本项目**不修改、不破解**任何 Microsoft 产品，也不绕过任何访问控制。
- 壁纸图片的版权归 **Microsoft / Bing 及对应摄影师**所有。本项目只是下载并设置桌面背景，
  不对图片主张任何权利，也不将其用于再分发。**请勿把下载到的图片用于商业用途。**

---

## 五、致谢名单（Acknowledgements）

- **[star2000](https://github.com/star2000)** —— 原项目 [BingWallpaper](https://github.com/star2000/BingWallpaper)
  作者。本项目沿用了它的功能目标、触发时刻、环境变量命名，以及「任务名必须带命名空间」这一实践。
- **Bing Wallpaper 团队与 Microsoft** —— 提供公开的每日图接口。
- 所有在 Issue 里报告过问题、提交过 PR 的使用者。

---

## English Summary

**BingWallpaperLocal** is an independent C#/.NET Framework 4.8 rewrite of
**[star2000/BingWallpaper](https://github.com/star2000/BingWallpaper)** (GPL-3.0, PowerShell) —
a Windows tool that sets the Bing picture of the day as the desktop wallpaper.

It is **not** a fork and **not** an official successor. No source code was copied: the original is
PowerShell, this project is C#. What it intentionally carries over is the *idea* — one run per day at
00:00 UTC with catch-up on missed runs, configuration through the same environment variable names
(`WallpaperResolution`, `WallpaperEnSearch`, `WallpaperDaysAgo`, `WallpaperPath`), and a namespaced
scheduled task name. This project registers its own task, `BingWallpaperLocal`, and never touches
`\star2000\BingWallpaper`.

BingWallpaperLocal is released under the **GNU General Public License v3.0**, the same license as the
original project. See [LICENSE](LICENSE).

"Bing" is a trademark of Microsoft Corporation. This project is not affiliated with, endorsed by, or
sponsored by Microsoft.
