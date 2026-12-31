<img width="2052" height="1311" alt="preview-dark" src="https://github.com/user-attachments/assets/a30660ad-749c-4130-8a78-0a980ec84c66" />
<div align="center">

# Axiom · 源节点

**A free, local-first Windows desktop hub for personal use — Binary-Only Release (`v1.4.1`)**  
**免费的本地优先 Windows 桌面中枢，供个人使用 —— 仅提供安装包与便携版**

[![Release](https://img.shields.io/badge/Release-v1.4.1-2ea44f?style=flat-square)](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.1)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#downloads--下载)
[![Runtime](https://img.shields.io/badge/.NET%208%20Desktop%20Runtime-x64-512BD4?style=flat-square)](#downloads--下载)
[![Languages](https://img.shields.io/badge/Languages-9%20%7C%201245%20Keys-6f42c1?style=flat-square)](#highlights)
[![License](https://img.shields.io/badge/License-All%20Rights%20Reserved-d73a49?style=flat-square)](#copyright--source-usage--版权与源码使用)

[English](#highlights) · [简体中文](#源节点--axiom-141) · [Downloads / 下载](#downloads--下载) · [License / 许可声明](./LICENSE)

</div>

---

## Downloads / 下载

> **Requirements / 运行环境**：Windows 10 / 11 (x64) · `.NET 8 Desktop Runtime (x64)`

| Edition / 版本 | File / 文件名 | SHA-256 |
| :--- | :--- | :--- |
| **Installer / 安装版** | [`Axiom-v1.4.1-win-x64-Setup.exe`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.1/Axiom-v1.4.1-win-x64-Setup.exe) | `4B11838E9A7E52406AD3086E669FD78735C5134B1102A5B6E3324F09A8C2B9BC` |
| **Portable / 便携版** | [`Axiom-v1.4.1-win-x64.zip`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.1/Axiom-v1.4.1-win-x64.zip) | `E4BCE34DBA6FFF4A7F936E0881C1D8AFCAE9B66227D25F1EDA6675269EAFFC35` |

📎 [`SHA256SUMS.txt`](https://github.com/Dunlebudore/Axiom/releases/download/v1.4.1/SHA256SUMS.txt) · 📦 [Release Page / 发布页](https://github.com/Dunlebudore/Axiom/releases/tag/v1.4.1)

* **Install / Upgrade**: Run `Setup.exe` to install or upgrade in the same directory. Upgrades preserve `data\` and local credentials.
* **Portable**: Extract the entire ZIP archive and run `app\Hub.exe`.
* **Security Note**: Unsigned builds may trigger Windows SmartScreen. Verify the SHA-256 checksum (`Get-FileHash <file> -Algorithm SHA256`) before launching.

---

## Highlights

* **Quick Recall, Command Palette & Mini Status Bar**: Press `Alt + Space` to summon Axiom, `Alt + K` (or in-window `Ctrl + K`) to launch the global Command Palette, and toggle the floating Mini Status Bar (including a **Seelen UI compact mode**) with DWM 4-edge auto-docking.
* **Built-In Native Wireless Peripheral Battery**: Direct, driver-free Win32 HID (**Razer / Logitech HID++ 2.0**) and pure Win32 **BLE GATT** (`0x180F` / `0x2A19`) battery telemetry synced live to the top-right device chip—with zero GPL code bundled.
* **Anti-Jitter Telemetry & Inline HDR**: Fixed-width `CPU`, `GPU`, and `RAM` readings paired with refresh rate and an inline `HDR` switch *(requires a compatible display)*.
* **Scenes, Workflows & Recurring To-Dos**: Switch scenes with one-click Win32 power-plan changes and safe app minimizing; manage daily/weekly/monthly recurring to-dos alongside the Clipboard / Scratchpad / Phrase / Offline OCR-to-Todo loop.
* **Developer & Ecosystem Guards**: Built-in **Agent Sentinel**, **Dev Radar** (local TCP port & Git worktree overview), **SmartAudioGuard** (anti-HDMI/DP audio hijack + full-charge battery guard), and **Seelen UI** desensitized `status.json` bridge with Game HDR transaction rollback.
* **Concurrency-Safe Local Storage & 9 Languages**: Atomic conditional writes prevent silent external overwrites across stores; 9 interface languages share **1,245 translation keys** with zero extra third-party NuGet dependencies.

---

## 源节点 · Axiom 1.4.1

免费的本地优先 Windows 桌面中枢，供个人使用，仅提供安装包与便携版。

* **安装与便携说明**：适用于 Windows 10/11 x64，需 `.NET 8 桌面运行时 (x64)`。安装版请选择原目录覆盖升级，完整保留 `data\` 与本地凭据；便携版请完整解压后运行 `app\Hub.exe`。未签名程序可能触发 Windows SmartScreen，请先核对上方 SHA-256 校验值。
* **一键呼出、命令面板与迷你状态条**：`Alt + Space` 随时呼出主窗，`Alt + K`（窗内 `Ctrl + K`）打开全局命令面板；桌面迷你悬浮状态条支持 **Seelen UI 精简模式** 并搭配 DWM 四边自动贴边收起。
* **原生无线外设电量（免外部驱动）**：内置纯原生 Win32 HID（**Razer / Logitech HID++ 2.0**）与纯 Win32 **BLE GATT**（`0x180F` / `0x2A19`）电量直读，与右上角设备芯片实时联动，不捆绑任何 GPL 代码。
* **防抖监控顶栏与 HDR 直控**：定宽数字展示 `CPU`、`GPU`、内存、刷新率与内联 `HDR` 开关*（HDR 需显示器支持）*。
* **场景工作流与效率闭环**：支持电源计划切换与按进程名安全最小化应用组；内置待办定时提醒与周期重复（日 / 周 / 月），打通剪贴板 / 草稿 / 短语 / 离线 OCR 转待办闭环。
* **开发者与生态守护**：内置 **Agent Sentinel**、**Dev Radar**（本地端口雷达与 Git Worktree 概览）、**SmartAudioGuard**（防 HDMI/DP 抢占与满电拔线提醒）及 **Seelen UI** 脱敏 `status.json` 桥接与游戏 HDR 事务回滚。
* **数据安全与 9 国语言**：全配置采用原子条件写入防外部覆盖；内置 9 种界面语言，共 **1,245 个翻译键**，免提权（`asInvoker`）运行。

---

## Copyright & Source Usage / 版权与源码使用

**Copyright (c) 2026 Dunlebudore. All Rights Reserved.**

Hosting on GitHub does **not** grant an open-source license. This release provides no source code and grants no permission to quote, copy, redistribute, or reuse the author's code or assets without explicit written consent. See [`LICENSE`](./LICENSE) for details.

**上传至 GitHub 不等于开放源码。** 本版本不提供源代码；未经作者明确书面同意，禁止引用、复制、再分发或复用作者的源码及资源。详见 [`LICENSE`](./LICENSE)。

---

<div align="center">
  <sub>Feedback & Bug Reports / 反馈与建议：<a href="https://github.com/Dunlebudore/Axiom/issues">GitHub Issues</a></sub>
</div>
