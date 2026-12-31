<div align="center">

# 源节点 · Axiom

**免费的本地优先 Windows 桌面中枢，供个人使用 —— 仅提供安装包与便携版（`v1.4.4`）**  
**A free, local-first Windows desktop hub for personal use — Binary-Only Release (`v1.4.4`)**

[![Release](https://img.shields.io/badge/Release-v1.4.4-2ea44f?style=flat-square)](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.4)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#下载与校验--downloads)
[![Runtime](https://img.shields.io/badge/.NET%208%20Desktop%20Runtime-x64-512BD4?style=flat-square)](#下载与校验--downloads)
[![Languages](https://img.shields.io/badge/Languages-9%20%7C%201287%20Keys-6f42c1?style=flat-square)](#中文介绍)
[![License](https://img.shields.io/badge/License-All%20Rights%20Reserved-d73a49?style=flat-square)](#版权与源码使用--copyright--source-usage)

[界面预览 / Screenshots](#界面预览--screenshots) · [下载与校验 / Downloads](#下载与校验--downloads) · [中文介绍](#中文介绍) · [English](#english) · [版权与许可 / License](#版权与源码使用--copyright--source-usage)

</div>

---

## 界面预览 / Screenshots

<div align="center">
  <img src="./docs/preview-focus-light.jpg" alt="源节点 Axiom v1.4.4 效率场景（白天模式）" width="100%" />
  <br />
  <sub>
    <b>效率场景 · 白天模式</b>：待办定时与周期重复、快捷启动、剪贴板历史、极简便签、常用短语、今日简报与顶栏硬件 / 原生外设电量<br />
    <b>Focus Scene · Light Theme</b>: Recurring To-Dos, Quick Launch, Clipboard History, Scratchpad, Phrases, Daily Brief & Native Hardware / Peripheral Bar
  </sub>
</div>

<br />

<div align="center">
  <img src="./docs/preview-relax-dark.jpg" alt="源节点 Axiom v1.4.4 休闲场景（黑夜模式）" width="100%" />
  <br />
  <sub>
    <b>休闲场景 · 黑夜模式</b>：Steam 游戏库与继续游玩、音频与混音、显示刷新率与 HDR、游戏准备实时网速双折线<br />
    <b>Relax & Gaming Scene · Dark Theme</b>: Steam Library & Continue Playing, Audio & Mixer, Refresh Rate & Inline HDR, Game Readiness Telemetry
  </sub>
</div>

<br />

<div align="center">
  <img src="./docs/preview-palette-dark.jpg" alt="源节点 Axiom v1.4.4 快捷命令面板（黑夜模式）" width="100%" />
  <br />
  <sub>
    <b>快捷命令面板 · 黑夜模式</b>：`w:` 运行中窗口秒切、`p:` Git 仓库与 Worktree 快跳、MRU 常用命令重启持久化与前缀提示条<br />
    <b>Command Palette · Dark Theme</b>: `w:` Open Window Switcher, `p:` Git Repo & Worktree Quick Jump, Persistent MRU & Prefix Hint Bar
  </sub>
</div>

---

## 下载与校验 / Downloads

> **运行环境 / Requirements**：Windows 10 / 11 (x64) · `Microsoft .NET 8 Desktop Runtime (x64)`

| 版本 / Edition | 文件名 / File | SHA-256 |
| :--- | :--- | :--- |
| **安装版 / Installer** | [`Axiom-v1.4.4-win-x64-Setup.exe`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.4/Axiom-v1.4.4-win-x64-Setup.exe) | `F9C820E26E12F00550506C567C996541089ADE9F0FD047F0A1CB50011590CAB1` |
| **便携版 / Portable** | [`Axiom-v1.4.4-win-x64.zip`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.4/Axiom-v1.4.4-win-x64.zip) | `F1E61348BDF10CCDAEE1C2DA878526B44C6FB38B4C171C6FEBAF1B4B752BF37A` |

📎 [`SHA256SUMS.txt`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.4/SHA256SUMS.txt) · 📦 [发布页 / Release Page](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.4)

* **安装 / 覆盖升级**：运行 `Setup.exe` 并选择原目录即可安装或升级；升级与默认卸载均完整保留 `data\` 配置与本地凭据。  
  **Install / Upgrade**: Run `Setup.exe` to install or upgrade in the same directory; upgrades and default uninstall preserve `data\` and local credentials.
* **绿色便携版**：将 ZIP 压缩包完整解压后运行 `app\Hub.exe`。  
  **Portable**: Extract the entire ZIP archive and run `app\Hub.exe`.
* **安全提示**：未签名程序可能触发 Windows SmartScreen，运行前请使用 `Get-FileHash <文件名> -Algorithm SHA256` 核对上方校验值。  
  **Security Note**: Unsigned builds may trigger Windows SmartScreen; verify the SHA-256 checksum (`Get-FileHash <file> -Algorithm SHA256`) before launching.

---

## 中文介绍

**源节点 · Axiom** 是一款免费、克制、本地优先的 Windows 桌面效率与游戏辅助中枢（免提权 `asInvoker` 运行，零广告、零遥测）。

* **一键呼出、命令面板与迷你状态条**：按 `Alt + Space` 随时呼出主窗，按 `Alt + K`（窗内 `Ctrl + K`）打开全局快捷命令面板——支持 **`w:` 运行中窗口秒切**、**`p:` Git 仓库与 Worktree 快跳**、**MRU 常用命令重启持久化**、`150ms` 防抖异步 `f:` Everything 秒搜、`=` 即时计算/单位换算（回车复制）与前缀提示条；桌面迷你悬浮状态条支持 **Seelen UI 友好精简模式**，搭配基于 `DWMWA_EXTENDED_FRAME_BOUNDS` 的四边贴边自动收起与全屏免打扰。
* **原生无线外设电量（免外部驱动）**：内置纯原生 Win32 HID（**Razer / Logitech HID++ 2.0**）与纯 Win32 **BLE GATT**（`0x180F` / `0x2A19`）电量直读，与右上角设备芯片实时联动，不捆绑任何 GPL 代码。
* **防抖监控顶栏与内联 HDR 直控**：定宽数字展示 `CPU`、`GPU` 与内存，消除数值变化时的抖动与折行；同列整合显示器刷新率与内联 `HDR` 开关*（HDR 需显示器支持）*，并支持音频输出快捷切换与混音。
* **效率 / 休闲双场景与工作流闭环**：支持自定义布局、电源计划切换与按进程名安全最小化应用组；效率场景整合待办定时提醒与周期重复（日 / 周 / 月）、快捷启动坞、剪贴板历史、极简便签、常用短语、今日简报与离线 OCR 一键转待办。
* **Steam 游戏库与中立加速探测**：本地只读解析 Steam 游戏库，提供「继续游玩」与全图标库弹窗、实时网速双折线及中立加速工具探测（含 **Watt Toolkit / Steam++**，无推荐排序或广告倾向）。
* **开发者与生态守护**：工具箱新增 **Dev 雷达**（监听端口 4 秒两段式安全结束、异步 Git/Worktree 脉搏与目录选择器）、**Agent Sentinel**（未读徽标同步顶栏与迷你条悬停摘要、`[HH:mm]` 时间戳、清空与额度燃尽预警预设）、**SmartAudioGuard**（尊重手动切换非黑名单设备，阻断 HDMI/DP 劫持 + 满电拔线提醒预设），以及 **Seelen UI** 脱敏 `status.json` 桥接与游戏会话 HDR/平铺自动回滚。
* **可靠软件内自动更新**：兼容提权硬件传感器（`Sensors.exe`）退出等待（免提权 Win32 轮询），更新出错后自动显示详细错误、递归清理 `.upgrade-*` 暂存目录并自动重新拉起旧版主程序防止丢失；更新弹窗支持按当前界面语言自动选段展示。
* **并发防覆盖与 9 国语言**：所有核心配置统一采用原子条件写入与快照校验，杜绝外部修改导致的静默覆盖；内置 **9 国界面语言**（共 **1,287 个翻译键**零差异），零新增第三方 NuGet 依赖。

---

## English

**Axiom (源节点)** is a free, restrained, local-first Windows desktop hub for everyday productivity and gaming (runs unelevated as `asInvoker`, zero ads, zero telemetry).

* **Quick Recall, Command Palette & Mini Status Bar**: Press `Alt + Space` to summon the main window and `Alt + K` (or in-window `Ctrl + K`) to open the global Command Palette — featuring **`w:` open window switching**, **`p:` Git repo/worktree quick jump**, **persistent MRU across restarts**, `150ms` debounced async `f:` Everything search, `=` quick calculator & unit converter (Enter copies result), and a subtle prefix hint bar; toggle the floating desktop Mini Status Bar (including a **Seelen UI compact mode**) with DWM 4-edge auto-docking (`DWMWA_EXTENDED_FRAME_BOUNDS`) and true fullscreen quiet detection.
* **Built-In Native Wireless Peripheral Battery (Driver-Free)**: Direct native Win32 HID (**Razer / Logitech HID++ 2.0**) and pure Win32 **BLE GATT** (`0x180F` / `0x2A19`) battery telemetry synced live to the top-right device chip—with zero GPL code bundled.
* **Anti-Jitter Telemetry Bar & Inline HDR**: Fixed-width `CPU`, `GPU`, and `RAM` readouts eliminate shifting and wrapping; paired inline with monitor refresh rate, an `HDR` toggle *(requires a compatible display)*, quick audio output switching, and per-app mixing.
* **Focus / Relax Dual Scenes & Productivity Loop**: Supports custom layouts, one-click Win32 power-plan switching, and safe process-name app minimizing; Focus mode brings together scheduled/recurring to-dos (daily/weekly/monthly), Quick Launch, Clipboard History, Scratchpad, Phrase snippets, Daily Brief, and offline OCR-to-Todo actions.
* **Steam Library & Neutral Accelerator Detection**: Read-only local Steam library parsing with Continue Playing, a full-icon library window, live dual-line network throughput telemetry, and neutral local accelerator detection (including **Watt Toolkit / Steam++**) with zero promoted providers.
* **Developer & Ecosystem Guards**: Quick Tools now includes **Dev Radar** (2-step 4s PID-reuse-safe port kill, async Git/worktree pulse & folder picker), **Agent Sentinel** (unread badges synced to top bar & mini-bar hover tooltip, `[HH:mm]` timestamps, Clear & quota alert presets), **SmartAudioGuard** (respects manual switches to non-ignored devices while blocking HDMI/DP hijacks + full-charge unplug presets), and a **Seelen UI** desensitized `status.json` bridge with automatic game-session HDR/tiling rollback.
* **Resilient In-App Auto-Updater**: Cleanly waits on elevated hardware sensors (`Sensors.exe`) via unelevated Win32 polling, displays detailed diagnostics on failure, recursively cleans `.upgrade-*` staging folders, and automatically relaunches the intact previous executable; update notes auto-select by current UI language.
* **Concurrency-Safe Storage & 9 Languages**: Atomic conditional writes and snapshot verification prevent silent external overwrites across stores; ships with **9 interface languages** sharing **1,287 translation keys** with zero diff and zero additional third-party NuGet dependencies.

---

## 版权与源码使用 / Copyright & Source Usage

**Copyright (c) 2026 Dunlebudore. All Rights Reserved.**

**上传至 GitHub 不等于开放源码。** 本版本不提供源代码；未经作者明确书面同意，禁止引用、复制、再分发或复用作者的源码及资源。详见 [`LICENSE`](./LICENSE)。

Hosting on GitHub does **not** grant an open-source license. This release provides no source code and grants no permission to quote, copy, redistribute, or reuse the author's code or assets without explicit written consent. See [`LICENSE`](./LICENSE) for details.

---

<div align="center">
  <sub>反馈与建议 / Feedback & Bug Reports：<a href="https://github.com/Dunlebudore/Axiom/issues">GitHub Issues</a></sub>
</div>
