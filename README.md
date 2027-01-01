<div align="center">

# 源节点 · Axiom

**免费的本地优先 Windows 桌面中枢，供个人使用 —— 仅提供安装包与便携版（`v1.5.0`）**  
**A free, local-first Windows desktop hub for personal use — Binary-Only Release (`v1.5.0`)**

[![Release](https://img.shields.io/badge/Release-v1.5.0-2ea44f?style=flat-square)](https://github.com/Dunlebudore/Axiom/releases/tag/v1.5.0)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#下载与校验--downloads)
[![Runtime](https://img.shields.io/badge/.NET%208%20Desktop%20Runtime-Bundled%20in%20Standalone-512BD4?style=flat-square)](#下载与校验--downloads)
[![Languages](https://img.shields.io/badge/Languages-9%20%7C%201495%20Keys-6f42c1?style=flat-square)](#中文介绍)
[![License](https://img.shields.io/badge/License-All%20Rights%20Reserved-d73a49?style=flat-square)](#版权与源码使用--copyright--source-usage)

[界面预览 / Screenshots](#界面预览--screenshots) · [下载与校验 / Downloads](#下载与校验--downloads) · [中文介绍](#中文介绍) · [English](#english) · [版权与许可 / License](#版权与源码使用--copyright--source-usage)

</div>

---

**[v1.5.0 更新说明 / Release notes](https://github.com/Dunlebudore/Axiom/releases/tag/v1.5.0)**  
修复首次安装、外设电量和剪贴板问题，查看本地模型额度与重置提醒。  
Fixes for first-time setup, battery readings and clipboard handling, plus local AI quota checks and reset alerts.

## 界面预览 / Screenshots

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
>
> - **第一次安装 / 不确定电脑有没有 .NET 8**　推荐 [**独立免环境包 `Standalone.zip`（约 60.5 MB）**](https://github.com/Dunlebudore/Axiom/releases/download/v1.5.0/Axiom-v1.5.0-win-x64-Standalone.zip)。先完整解压，再双击 `一键安装 Axiom (首次安装点我).cmd`。若缺少 .NET 8 桌面运行时（x64），脚本会用包内的微软官方安装程序离线补齐，确认环境就绪后打开 Axiom 安装器。  
>   **First install / Unsure about .NET 8**　Download **`Standalone.zip`** (60.5 MB). Extract all files and double-click `一键安装 Axiom (首次安装点我).cmd`. It installs the bundled Microsoft .NET 8 Desktop Runtime (x64) offline if needed, then opens Axiom Setup.
>
> - **非首次安装 / 已有 .NET 8 桌面运行时**　推荐 [**轻量安装包 `Setup.exe`（约 5.8 MB）**](https://github.com/Dunlebudore/Axiom/releases/download/v1.5.0/Axiom-v1.5.0-win-x64-Setup.exe)。升级时选择原安装目录。若系统提示缺少运行时，请按提示前往微软官网下载，或改用上面的独立包。  
>   **Upgrading / Already have .NET 8 Desktop Runtime**　Choose **`Setup.exe`** (5.8 MB) and select your existing installation folder. If Windows prompts for the runtime, follow the Microsoft download link or use the standalone bundle.

| 版本 / Edition | 文件名 / File | 大小 / Size | 适用场景 / Best for | SHA-256 |
| :--- | :--- | ---: | :--- | :--- |
| **独立免环境包 / Standalone** | [`Axiom-v1.5.0-win-x64-Standalone.zip`](https://github.com/Dunlebudore/Axiom/releases/download/v1.5.0/Axiom-v1.5.0-win-x64-Standalone.zip) | 60.5 MB | 首次安装，内含微软签名运行时 / First install, signed Microsoft runtime included | `6C854946AE2D0FCFFC39C7A2C020512D752AA435120E8C0528E3C4123DDC67B1` |
| **轻量安装版 / Setup** | [`Axiom-v1.5.0-win-x64-Setup.exe`](https://github.com/Dunlebudore/Axiom/releases/download/v1.5.0/Axiom-v1.5.0-win-x64-Setup.exe) | 5.8 MB | 已有运行时或覆盖升级 / Existing runtime or upgrades | `4C760BF0401D1CAFAB5A1DDDDA91F8B93EC78D4403C6B4ED9DA47C9D9114488C` |
| **绿色便携版 / Portable** | [`Axiom-v1.5.0-win-x64.zip`](https://github.com/Dunlebudore/Axiom/releases/download/v1.5.0/Axiom-v1.5.0-win-x64.zip) | 4.3 MB | 完整解压后运行 `app\Hub.exe`，需 .NET 8 桌面运行时 / Extract and run with .NET 8 Desktop Runtime | `F8757707045E1D491792389DEEB18FAD0B5C36A588C141BB7DA26677FE5772AF` |

📎 [`SHA256SUMS.txt`](https://github.com/Dunlebudore/Axiom/releases/download/v1.5.0/SHA256SUMS.txt) · 📦 [发布页 / Release notes](https://github.com/Dunlebudore/Axiom/releases/tag/v1.5.0)

**升级前 / Before upgrading**　先退出 Axiom 并备份 `data\`。便携版请保留自己的数据目录。  
Quit Axiom and back up `data\` first. Keep your existing data folder when upgrading the portable edition.

**校验下载 / Verify your download**　可在下载目录用 PowerShell 计算文件的 SHA-256，与上表或校验清单比对。若不一致，请勿运行。  
In PowerShell, run the command below in your download folder. Compare the result with the table or checksum file. Do not run a file if the hashes differ.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath ".\Axiom-v1.5.0-win-x64-Setup.exe"
```

---

## 中文介绍

**源节点 · Axiom** 是一款供个人免费使用的 Windows 桌面中枢。日常工作用效率场景，玩游戏时切换到休闲场景。按 `Alt + Space` 呼出主窗，按 `Alt + K` 或在窗口内按 `Ctrl + K` 打开命令面板。

### v1.5.0 修复了什么

- **安装目录**　可使用任一本机固定硬盘。首次安装请选择可写的专用空目录。选中 Program Files 或 app 时，请核对安装器建议的实际位置。
- **旧版修复**　从托盘退出 Axiom，备份 data 和 backup 后直接运行新安装包，确认原目录并选择“覆盖修复”。无需先卸载。遇到程序占用请退出后重试。新版卸载默认保留数据和备份。
- **更换安装位置**　识别到原目录后，可选“迁移到新目录（保留原件）”。请选择独立、可写且支持 Windows 文件权限的空目录。确认后复制并核对 data（含已保存的凭据）和 backup，更新本程序的快捷方式和已有自启动。旧目录仍在，迁移完成后请只运行新目录中的程序。
- **其他盘符**　修复快捷方式、应用图标、AI 额度和开发工具等功能对盘符的额外限制，保留用户设置的排除项。已安装 v1.5.0 的用户如需本次修复，请手动下载安装，同版本不会弹出自动更新提示。

- **安装与更新**　修复独立包启动脚本解析失败和误读运行时安装结果的问题。运行环境就绪后才会打开安装器。启动检查与手动检查更新分别遵循授权设置。
- **外设电量**　换手柄时清除上一台设备的电量和充电状态。只知道电量档位或有线连接时，按实际状态显示。过期和休眠读数不会触发低电量提醒。
- **剪贴板和待办**　预览与命令面板隐藏已识别链接中的敏感参数，并阻止将这类链接存入短语或待办。识别文字转待办失败时会提示保存失败。
- **场景与专注**　较新版本的场景文件只读打开，避免误重置。专注期间若关联待办改了名称或日期，完成前会显示变化，请你确认。

### 查看本地模型额度与重置提醒

1. 点击顶部的 **AI 额度**，选择 **本地多模型探查**。授权后，Axiom 每 2 分钟检查一次可用的本地来源，也可以点 **一键重试**。
2. 在同一面板对照 Codex、Antigravity 和 Claude 的可用数据。来源提供时间窗口时会显示 5 小时、7 天等窗口的余量和重置倒计时。Claude 本地用量统计与账户剩余额度分开显示。还可从 `data\quota-sources\*.json` 补充本地数据。
3. 开启 **AI Agent 统一哨兵** 后，若余量不超过 50% 且预计在 30 分钟内重置，Axiom 会提前提醒。若相邻两次读数从 50% 或以下升到 75% 或以上，会提示额度恢复。同一模型的同类提醒间隔至少 30 分钟。
4. **重置雷达** 可订阅 [Radar Ultra](https://radarultra.com/zh-hans) 的公开预告和确认消息。公告面向服务整体，个人额度以账户实际读数为准。订阅、Codex 账户查询和 API 查询均需相应联网许可。

### 桌面工具

- **效率**　把邮件、番茄钟、定时与重复待办、便签和常用短语安排在同一页。拖动卡片可切换左右列或通栏显示。
- **休闲**　按 Steam、Epic 或本地来源浏览游戏，继续最近一次游玩，查看外设电量、网速并调整混音。
- **快捷操作**　命令面板中输入 `w:` 切换窗口、`p:` 查找 Git 仓库和工作树、`f:` 调用 Everything，或输入 `=` 计算。桌面迷你状态条可按需选择显示项目。
- **外观与联网**　提供十套配色和九种界面语言。可在设置中查看各项功能的联网条件、发送内容和关闭方式。

感谢 **Radar Ultra** 提供重置动态，也感谢分享问题、复现步骤和验证结果的每位用户。

---

## English

**Axiom** is a free Windows desktop hub for personal use. Switch between Focus for work and Gaming for downtime. Press `Alt + Space` to bring up Axiom or `Alt + K` to open the command palette. Inside Axiom, `Ctrl + K` also opens the palette.

### Fixes in v1.5.0

- **Installation folder**　Choose a writable, dedicated folder on any fixed local drive. The installer suggests a separate folder when you select Program Files or app.
- **Repair**　Quit Axiom from the tray, back up data and backup, then run the revised installer and confirm the original folder. No prior uninstall is required. If files are busy, close the app and retry. Uninstalling keeps user data and backups.
- **Move installation**　Once the installer finds the previous installation, you can opt to migrate to a separate empty folder that supports Windows file permissions. It copies and verifies data (including saved credentials) and backup, and redirects existing Axiom shortcuts and startup entries. The originals remain in place. Use only the new installation after migration.
- **Drive support**　Shortcuts, application icons, AI quota sources and developer tools respect user exclusions without restricting drive letters. If you already use v1.5.0, download the revised installer manually. Same-version updates do not trigger an automatic prompt.

- **Setup and updates**　The standalone launcher now handles command parsing and runtime installer exit codes correctly. It starts Setup only once the runtime is ready. Startup and manual update checks respect their own permissions.
- **Peripheral batteries**　Switching controllers clears the previous device’s battery level and charging state. If the device reports only a range or a wired connection, Axiom shows that status. Stale readings and sleeping devices no longer trigger low-battery alerts.
- **Clipboard and tasks**　Previews and the command palette hide recognized sensitive link parameters. Axiom blocks these links from saved phrases and tasks, and reports failures when saving recognized text as a task.
- **Scenes and focus**　Newer scene files open read-only to prevent accidental resets. If a linked task changes during a focus session, you can review the new name or date before marking it complete.

### Local AI quota checks and reset alerts

1. Open **AI Quota** in the top bar and choose **Multi-model local probe**. With permission, Axiom checks available local sources every two minutes. You can also retry manually.
2. Compare available readings from Codex, Antigravity and Claude. Where supported, the panel shows remaining quota and reset times for windows such as five hours and seven days. Local Claude usage statistics are separate from account balances. You can add local data in `data\quota-sources\*.json`.
3. **AI Agent Sentinel** can warn you when quota is at 50% or less and a known reset is due within 30 minutes. It also flags a recovery from 50% or less to at least 75% between readings. Repeated alerts of the same type for a model are spaced at least 30 minutes apart.
4. **Reset Radar** shows public forecasts and confirmations from [Radar Ultra](https://radarultra.com). Check your account for your own remaining quota. The feed, Codex account queries and API requests require network permission.

### Desktop tools

- **Focus**　Arrange mail, a Pomodoro timer, recurring tasks, notes and saved phrases in two columns or across the full width.
- **Gaming**　Browse Steam, Epic and local games, resume a recent session, check battery levels and network speeds, or adjust the audio mixer.
- **Shortcuts**　Use `w:` for windows, `p:` for Git repositories and worktrees, `f:` for Everything search and `=` for calculations. Choose which readings appear on the desktop mini monitor.
- **Appearance and connections**　Choose from ten color presets and nine interface languages. Settings explain when features go online, what they send and how to turn them off.

Thanks to **Radar Ultra** for the reset feed and to everyone who reported issues, shared reproduction steps and tested fixes.

---

## 版权与源码使用 / Copyright & Source Usage

**Copyright (c) 2026 Dunlebudore. All Rights Reserved.**

**上传至 GitHub 不等于开放源码。** 本版本不提供源代码；未经作者明确书面同意，禁止引用、复制、再分发或复用作者的源码及资源。详见 [`LICENSE`](./LICENSE)。

Hosting on GitHub does **not** grant an open-source license. This release provides no source code and grants no permission to quote, copy, redistribute, or reuse the author's code or assets without explicit written consent. See [`LICENSE`](./LICENSE) for details.

---

<div align="center">
  <sub>反馈与建议 / Feedback & Bug Reports：<a href="https://github.com/Dunlebudore/Axiom/issues">GitHub Issues</a></sub>
</div>
