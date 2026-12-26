<img width="2052" height="1311" alt="preview-dark" src="https://github.com/user-attachments/assets/a30660ad-749c-4130-8a78-0a980ec84c66" />
<div align="center">

# Axiom · 源节点

**A free, local-first Windows desktop hub for personal use — Binary-Only Release (`v1.2.0`)**  
**免费的本地优先 Windows 桌面中枢，供个人使用 —— 仅提供安装包与便携版**

[![Release](https://img.shields.io/badge/Release-v1.2.0-2ea44f?style=flat-square)](https://github.com/Dunlebudore/Axiom/releases/tag/v1.2.0)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#downloads--下载)
[![Runtime](https://img.shields.io/badge/.NET%208%20Desktop%20Runtime-x64-512BD4?style=flat-square)](#downloads--下载)
[![Languages](https://img.shields.io/badge/Languages-9%20%7C%20966%20Keys-6f42c1?style=flat-square)](#highlights)
[![License](https://img.shields.io/badge/License-All%20Rights%20Reserved-d73a49?style=flat-square)](#copyright--source-usage--版权与源码使用)

[English](#highlights) · [简体中文](#源节点--axiom-120) · [Downloads / 下载](#downloads--下载) · [License / 许可声明](./LICENSE)

</div>

---

## Downloads / 下载

> **Requirements / 运行环境**：Windows 10 / 11 (x64) · `.NET 8 Desktop Runtime (x64)`

| Edition / 版本 | File / 文件名 | SHA-256 |
| :--- | :--- | :--- |
| **Installer / 安装版** | [`Axiom-v1.2.0-win-x64-Setup.exe`](https://github.com/Dunlebudore/Axiom/releases/download/v1.2.0/Axiom-v1.2.0-win-x64-Setup.exe) | `1f4b466c0f042bb872fb788094e630ea0bf2590a6b9e43ef2564cee60fe4f36c` |
| **Portable / 便携版** | [`Axiom-v1.2.0-win-x64.zip`](https://github.com/Dunlebudore/Axiom/releases/download/v1.2.0/Axiom-v1.2.0-win-x64.zip) | `eeb3db62f29002110b7e71e2baf517ca2be2c32b0dfa6b3e3d4893c1164cae59` |

📎 [`SHA256SUMS.txt`](https://github.com/Dunlebudore/Axiom/releases/download/v1.2.0/SHA256SUMS.txt) · 📦 [Release Page / 发布页](https://github.com/Dunlebudore/Axiom/releases/tag/v1.2.0)

* **Install / Upgrade**: Run `Setup.exe` to install or upgrade in the same directory. Upgrades preserve `data\` and local credentials.
* **Portable**: Extract the entire ZIP archive and run `app\Hub.exe`.
* **Security Note**: Unsigned builds may trigger Windows SmartScreen. Verify the SHA-256 checksum (`Get-FileHash <file> -Algorithm SHA256`) before launching.

---

## Highlights

* **Quick Recall & Boss Key**: Press `Alt + Space` to bring up Axiom, or use the configurable boss key to switch straight back to **Focus**.
* **Anti-Jitter Split Top Bar & Inline HDR**: Fixed-width `CPU`, `GPU`, and `RAM` readings stay steady as values change. Refresh rate and the inline `HDR` switch sit on the left, with peripheral batteries on the right *(HDR requires a compatible display)*.
* **Dual Scenes & 10 Eye-Comfort Palettes**: Switch cleanly between **Focus** and **Relax**, paired with 10 curated eye-comfort themes.
* **Steam Library & Neutral Accelerator Detection**: Browse installed Steam games and launch with locally detected acceleration tools—including **Watt Toolkit (Steam++)**—with zero promoted providers.
* **9 Interface Languages**: Full coverage across 9 languages sharing **966 translation keys**.

### BatteryHub Integration
Thanks to **[BatteryHub](https://github.com/krisgfx/Wireless-Device-Battery-Monitor)** for its external peripheral battery telemetry. Axiom reads the local `status.json` file strictly in **read-only mode**, offering 4 brand-neutral icon styles, channel priority deduplication, and active-channel (`via`) hover tooltips. Axiom does **not** bundle BatteryHub or any of its GPL code.

---

## 源节点 · Axiom 1.2.0

免费的本地优先 Windows 桌面中枢，供个人使用，仅提供安装包与便携版。

* **安装与便携说明**：适用于 Windows 10/11 x64，需 `.NET 8 桌面运行时 (x64)`。安装版请选择原目录覆盖升级，完整保留 `data\` 与本地凭据；便携版请完整解压后运行 `app\Hub.exe`。未签名程序可能触发 Windows SmartScreen，请先核对上方 SHA-256 校验值。
* **一键呼出与老板键**：按下 `Alt + Space` 随时呼出工作台，并可通过自定义老板键快速切回「工作学习」模式。
* **防抖分流顶栏与 HDR 直控**：顶栏左侧以定宽数字展示 `CPU`、`GPU` 和内存，消除数值变化时的抖动；刷新率与 `HDR` 开关同列显示，右侧集中展示外设电量*（HDR 需显示器支持）*。
* **双场景与 10 套护眼配色**：支持「工作学习」与「休闲」两种场景，内置 10 套低疲劳护眼配色。
* **Steam 游戏库与中立加速探测**：浏览本机已安装的 Steam 游戏，自主选用探测到的加速工具（含 **Watt Toolkit / Steam++**），无推荐排序或广告倾向。
* **9 国界面语言**：内置 9 种界面语言，共 **966 个翻译键**。

### BatteryHub 致谢
感谢 **[BatteryHub](https://github.com/krisgfx/Wireless-Device-Battery-Monitor)** 提供外部外设电量数据。Axiom 仅以只读方式读取其本地 `status.json`，提供 4 套无品牌通用电量样式、按通道优先级去重，并在悬停提示中显示当前生效通道（`via`）。本发布包**不捆绑** BatteryHub 及其任何 GPL 代码。

---

## Copyright & Source Usage / 版权与源码使用

**Copyright (c) 2026 Dunlebudore. All Rights Reserved.**

Hosting on GitHub does **not** grant an open-source license. This release provides no source code and grants no permission to quote, copy, redistribute, or reuse the author's code or assets without explicit written consent. See [`LICENSE`](./LICENSE) for details.

**上传至 GitHub 不等于开放源码。** 本版本不提供源代码；未经作者明确书面同意，禁止引用、复制、再分发或复用作者的源码及资源。详见 [`LICENSE`](./LICENSE)。

---

<div align="center">
  <sub>Feedback & Bug Reports / 反馈与建议：<a href="https://github.com/Dunlebudore/Axiom/issues">GitHub Issues</a></sub>
</div>
