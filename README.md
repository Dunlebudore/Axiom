<div align="center">

# 源节点 · Axiom

**免费的本地优先 Windows 桌面中枢，供个人使用 —— 仅提供安装包与便携版（`v1.4.5`）**  
**A free, local-first Windows desktop hub for personal use — Binary-Only Release (`v1.4.5`)**

[![Release](https://img.shields.io/badge/Release-v1.4.5-2ea44f?style=flat-square)](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.5)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#下载与校验--downloads)
[![Runtime](https://img.shields.io/badge/.NET%208%20Desktop%20Runtime-Bundled%20in%20Standalone-512BD4?style=flat-square)](#下载与校验--downloads)
[![Languages](https://img.shields.io/badge/Languages-9%20%7C%201338%20Keys-6f42c1?style=flat-square)](#中文介绍)
[![License](https://img.shields.io/badge/License-All%20Rights%20Reserved-d73a49?style=flat-square)](#版权与源码使用--copyright--source-usage)

[界面预览 / Screenshots](#界面预览--screenshots) · [下载与校验 / Downloads](#下载与校验--downloads) · [中文介绍](#中文介绍) · [English](#english) · [版权与许可 / License](#版权与源码使用--copyright--source-usage)

</div>

---

## 界面预览 / Screenshots

**v1.5.0 实机预览**　新版正在完成发布检查，当前公开下载为 [v1.4.5](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.5)。  
**v1.5.0 preview**　These screenshots show the build undergoing final checks. The current public release is [v1.4.5](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.5).

<div align="center">
  <img src="./docs/preview-focus-light.png" alt="白天模式下的效率页，左侧是快捷启动与邮件，右侧是番茄钟与待办。Axiom Focus view in light mode." width="100%" />
  <br />
  <sub>
    <b>效率场景 · 白天模式</b>　把快捷启动、邮件、番茄钟和待办放在同一页，顶部显示 AI 额度与重置提醒。<br />
    <b>Focus · Light theme</b>　See shortcuts, mail, the Pomodoro timer and tasks together, with AI quota and reset alerts at the top.
  </sub>
</div>

<br />

<div align="center">
  <img src="./docs/preview-ai-quota.png" alt="AI 额度面板展示不同时间窗口的余量、重置倒计时和 Radar Ultra 动态。AI quota windows, countdowns and reset feed." width="520" />
  <br />
  <sub>
    <b>本地多模型检测 · 重置提醒</b>　对照不同模型的 5 小时和 7 天额度，查看下次重置倒计时与 Radar Ultra 公告。可用数据取决于来源。<br />
    <b>Local AI quota checks · Reset alerts</b>　Compare 5-hour and 7-day limits where available, see when a window resets and read Radar Ultra notices.
  </sub>
</div>

<br />

<div align="center">
  <img src="./docs/preview-relax-dark.png" alt="黑夜模式下的休闲页与本地游戏库，可按 Steam、Epic 和本地游戏筛选。Dark gaming view and local library." width="100%" />
  <br />
  <sub>
    <b>休闲场景 · 黑夜模式</b>　从最近玩过的游戏继续，按来源筛选游戏库，同时查看外设电量和网络吞吐。<br />
    <b>Gaming · Dark theme</b>　Resume a recent game, filter your library by source and keep an eye on peripheral batteries and network traffic.
  </sub>
</div>

<br />

<div align="center">
  <img src="./docs/preview-themes.png" alt="外观与护眼设置中的十套配色、日落切换和亮度滑块。Ten color presets, sunset switching and brightness controls." width="100%" />
  <br />
  <sub>
    <b>外观与护眼 · 暗夜琥珀</b>　从十套配色中选一个起点，微调背景、卡片和强调色，也可以随日出日落切换主题。<br />
    <b>Appearance · Amber at night</b>　Start with one of ten presets, adjust the background, cards and accent color, or switch themes at sunrise and sunset.
  </sub>
</div>

<br />

<div align="center">
  <img src="./docs/preview-desktop.png" alt="桌面左上角的圆形迷你状态条显示网络速度及 CPU 和 GPU 状态。Compact Axiom monitor in the upper-left corner." width="100%" />
  <br />
  <sub>
    <b>桌面 · 迷你状态条</b>　主窗口收起后，左上角的小圆窗显示网速、CPU 和 GPU 的负载与温度。<br />
    <b>Desktop · Mini monitor</b>　With the main window out of the way, the small circle at the top left shows network speeds, CPU and GPU load, and temperatures.
  </sub>
</div>

---

## 下载与校验 / Downloads

> **怎么选？/ Which Download Should I Choose?**
> - **第一次安装 / 不确定电脑有没有 .NET 8**：请下 **独立免环境包 `Standalone.zip`（约 60.3 MB）**，解压后双击 `一键安装 Axiom (首次安装点我).cmd` 全自动离线补齐微软官方运行时并安装。
> - **非首次用户 / 已有 .NET 8 环境**：请下 **轻量安装包 `Setup.exe`（约 5.5 MB）**，体积小巧下载快；若缺运行时会自动弹微软官方下载引导。

| 版本 / Edition | 文件名 / File | 大小 / Size | 推荐人群 / Recommendation | SHA-256 |
| :--- | :--- | ---: | :--- | :--- |
| **独立免环境包（推荐首次安装）** | [`Axiom-v1.4.5-win-x64-Standalone.zip`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.5/Axiom-v1.4.5-win-x64-Standalone.zip) | 60.3 MB | 首次安装 / 无 .NET 8 环境（内置微软官方签名运行时） | `E01A7BA4851EEAE7D94CEBF9F3D1C92B14C8610F665144AD4C9ABD678B34F7B5` |
| **轻量安装版（非首次/升级）** | [`Axiom-v1.4.5-win-x64-Setup.exe`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.5/Axiom-v1.4.5-win-x64-Setup.exe) | 5.5 MB | 已有 .NET 8 环境 / 覆盖升级（兼容软件内自动更新） | `21CF78BCC9865733FCC7431078056F2090F9C1384C00160AE93580BEF8D6EF7B` |
| **绿色便携版 / Portable** | [`Axiom-v1.4.5-win-x64.zip`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.5/Axiom-v1.4.5-win-x64.zip) | 4.1 MB | 解压即用、数据随目录存放（需本机已有 .NET 8） | `4A95DFE4AC38E11DD4697940DA6372ED2998F0424DB4EB03600F003A8FC821F2` |

📎 [`SHA256SUMS.txt`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.5/SHA256SUMS.txt) · 📦 [发布页 / Release Page](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.5)

* **安装 / 覆盖升级**：运行 `Setup.exe`（或 `Standalone.zip` 解压后的一键安装脚本）并选择原目录即可安装或升级；升级与默认卸载均完整保留 `data\` 配置与本地凭据。  
  **Install / Upgrade**: Run `Setup.exe` (or the one-click launcher inside `Standalone.zip`) in the same directory; upgrades and default uninstall preserve `data\` and local credentials.
* **安全提示**：未签名程序可能触发 Windows SmartScreen，点击「**更多信息**」→「**仍要运行**」即可；运行前可使用 `Get-FileHash <文件名> -Algorithm SHA256` 核对上方校验值。  
  **Security Note**: Unsigned builds may trigger Windows SmartScreen (**More info → Run anyway**); verify the SHA-256 checksum before launching.

---

## 中文介绍

**源节点 · Axiom** 是一款免费、克制、本地优先的 Windows 桌面效率与游戏辅助中枢（免提权 `asInvoker` 运行，零广告、零遥测）。

* **一键呼出、命令面板与迷你状态条**：按 `Alt + Space` 随时呼出主窗，按 `Alt + K`（窗内 `Ctrl + K`）打开全局快捷命令面板——支持词首缩写/模糊排序、**`w:` 运行中窗口秒切与最小化/置顶/安全关闭**、**`p:` Git 仓库与 Worktree 快跳及终端/IDE 启动**、**MRU 常用命令重启持久化**、`150ms` 防抖异步 `f:` Everything 秒搜、`=` 即时计算/单位换算；桌面迷你悬浮状态条支持 **Seelen UI 友好精简模式**与自定义显示字段，搭配四边贴边自动收起与全屏免打扰。
* **AI 多模型本地探查与官方重置雷达**：AI 额度弹窗统一精简为「**本地多模型探查**」（零凭据只读聚合 Codex 多桶、Antigravity、Claude 本地统计及 `data\quota-sources\*.json`）与「**API 接口查询**」双模式，旧版自定义路径收入可折叠高级项；内置 **Radar Ultra 官方重置雷达**（`https://radarultra.com/zh-hans`），打开即刷新、条目左对齐，结合双引擎重置预警与统一哨兵筛选（全部 / 告警 / 完成）。
* **自由拖拽排版与视觉打磨**：效率页默认将**番茄钟**（新增动态旋转矢量沙漏与无边框圆角进度条）与**邮件**上移至首屏；顶栏新增「**拖拽排版**」按钮，支持自由拖拽排序、移至左列 / 右列或切换通栏全宽，单列为空时另一列自动铺满自适应，编辑弹窗同步提供 `[自动|左列|右列|通栏]` 位置切换。
* **原生无线外设与手柄电量**：内置纯原生 Win32 HID（**Razer / Logitech HID++ 2.0**）与纯 Win32 **BLE GATT**（`0x180F` / `0x2A19`）直读，并增强 Windows 蓝牙与 XInput 手柄（含 GameSir 盖世小鸡）识别；顶部外设条智能优先展示主力设备与低电量设备，当接收器不上报电量百分比时诚实显示「已连」而不误报 `0%`。
* **Steam 游戏库、Dev 雷达与生态守护**：本地只读解析 Steam 游戏库，提供「继续游玩」与实时网速双折线；工具箱含 **Dev 雷达**（端口分类过滤、复制 URL、仓库终端与 4 秒安全结束）、**SmartAudioGuard** 与 **Seelen UI** 脱敏 `status.json` 桥接。
* **可靠自动更新与启动兜底**：兼容提权 `Sensors.exe` 安全退出等待与失败自恢复；`Hub.exe` 若误以管理员身份或移出 `app\` 启动会弹出友好提示，启动异常自动写入 `data\startup-crash.log`。
* **并发防覆盖与 9 国语言**：核心配置原子条件写入与快照校验；内置 **9 国界面语言**（共 **1,338 个翻译键**零差异），零新增第三方 NuGet 依赖。

---

## English

**Axiom (源节点)** is a free, restrained, local-first Windows desktop hub for everyday productivity and gaming (runs unelevated as `asInvoker`, zero ads, zero telemetry).

* **Quick Recall, Command Palette & Mini Status Bar**: Press `Alt + Space` to summon the main window and `Alt + K` (or in-window `Ctrl + K`) for the global Command Palette — initials/subsequence fuzzy matching, **`w:` open window switching & minimize/topmost/safe close**, **`p:` Git repo/worktree jump & terminal/IDE launch**, persistent MRU, async `f:` Everything search, and `=` calculator/unit converter. Floating Mini Status Bar supports custom visible fields, Seelen UI compact mode, DWM 4-edge auto-docking, and fullscreen quiet detection.
* **AI Multi-Model Local Probe & Official Reset Radar**: Consolidated AI Quota popup offers **Local Multi-Model Probe** (zero-credential aggregation of Codex buckets, Antigravity, Claude stats, and `data\quota-sources\*.json`) and **API Query** modes, plus **Radar Ultra** (`https://radarultra.com/zh-hans`) with left-aligned entries, auto-refresh on open, dual-engine reset alerts, and Agent Sentinel filtering.
* **Free Drag-and-Drop Layout & Polish**: **Pomodoro** (with animated spinning vector hourglass and borderless rounded progress bars) and **Mail** moved to the first screen; toggle **Arrange** mode to drag cards, move left/right, or span full width with automatic empty-column stretching.
* **Native Peripheral & Gamepad Battery**: Driver-free Win32 HID (**Razer / Logitech HID++ 2.0**) and **BLE GATT** battery telemetry plus Windows Bluetooth & XInput gamepad detection (e.g., GameSir), honestly showing `Conn.` when receivers do not report percentage.
* **Steam Library, Dev Radar & Guards**: Read-only local Steam library parsing, dual-line network telemetry, Dev Radar (filters, copy URL, repo terminal, PID-reuse-safe kill), SmartAudioGuard, and Seelen UI desensitized `status.json` bridge.
* **Reliable Updates & Startup Guard**: Cleanly handles elevated `Sensors.exe` exits with automatic rollback; friendly prompts when launched elevated or outside `app\`, and crash diagnostics logged to `data\startup-crash.log`.
* **9 Languages & Zero New Dependencies**: Ships with **9 interface languages** (`1,338` keys, zero diff) and atomic concurrency-safe storage.

---

## 版权与源码使用 / Copyright & Source Usage

**Copyright (c) 2026 Dunlebudore. All Rights Reserved.**

**上传至 GitHub 不等于开放源码。** 本版本不提供源代码；未经作者明确书面同意，禁止引用、复制、再分发或复用作者的源码及资源。详见 [`LICENSE`](./LICENSE)。

Hosting on GitHub does **not** grant an open-source license. This release provides no source code and grants no permission to quote, copy, redistribute, or reuse the author's code or assets without explicit written consent. See [`LICENSE`](./LICENSE) for details.

---

<div align="center">
  <sub>反馈与建议 / Feedback & Bug Reports：<a href="https://github.com/Dunlebudore/Axiom/issues">GitHub Issues</a></sub>
</div>
