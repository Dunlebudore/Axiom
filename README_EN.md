<div align="center">

# Axiom (源节点 · Axiom)

**A local-first, zero-dependency Windows desktop hub for native hardware telemetry, encrypted mail/to-dos, and offline utilities.**

[![Release](https://img.shields.io/badge/release-v1.0.0-blue.svg)](https://github.com/Dunlebudore/Axiom/releases/tag/v1.0.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20(x64)-0078D6.svg)](https://github.com/Dunlebudore/Axiom/releases)
[![NuGet Dependencies](https://img.shields.io/badge/3rd--party%20NuGet-0-brightgreen.svg)](#architecture--privacy)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

[简体中文](README.md) | **English**

</div>

---

## ✨ Key Features

* **🌍 Instant 4-Language Hot-Switching (No Restart Required)**
  * Built-in native localization for **English**, **简体中文**, **繁體中文**, and **日本語**.
  * Automatically matches your Windows display language on first launch, and switches instantaneously via `⋯ Settings → Language`.
* **🧱 Native Hardware & Peripheral Telemetry**
  * Powered purely by native Windows APIs (**Win32**, **Core Audio COM**, and **DisplayConfig**) to monitor CPU, GPU, RAM, network throughput, and active audio endpoints with minimal overhead.
  * Features 3-tier mouse model name resolution, native Windows Bluetooth peripheral battery monitoring, and low-battery system alerts.
* **📬 Local DPAPI-Encrypted Mail & Auto To-Do Extraction**
  * Supports IMAP / POP3 / SMTP with scripts stripped from message bodies and local caches encrypted via **Windows DPAPI** (`data\mail_cache\`).
  * Automatically extracts actionable to-dos from incoming messages and delivers native Windows Toast notifications.
* **🧰 Read-Only AI Quota Monitor & Offline Toolbox**
  * Click-to-refresh AI usage/quota tracking with built-in diagnostic error reporting.
  * Zero-dependency utilities: word counter, text/newline cleaner, offline QR code generator, multi-timezone clock, native Windows offline OCR, unit converter, and SHA-256 file hash verifier.
* **💬 Dual-Channel Feedback & Semantic Update Checker**
  * Built-in feedback dialog supporting one-click pre-filled [GitHub Issues](https://github.com/Dunlebudore/Axiom/issues) (with automatic clipboard fallback for long bodies) and a login-free `mailto:` fallback.
* **🎨 Restrained, Jitter-Free UI**
  * Unified **Light / Dark / Eye-Care** themes across all windows and dialogs.
  * Uses tabular numerals (`Tabular`) to prevent numeric jitter during live updates, with responsive card wrapping for narrow viewports (< 1190px).

---

## 📦 Installation & Verification

### System Requirements
* **OS**: Windows 10 (1903+) or Windows 11 (64-bit)

### Quick Start
1. Download `Axiom-v1.0.0-win-x64.zip` from the [Releases](https://github.com/Dunlebudore/Axiom/releases/tag/v1.0.0) page.
2. Extract to any non-system-protected folder and run `Hub.exe`.
3. On first launch, use the single-step onboarding dialog to grant or restrict network access and local hardware telemetry permissions.

### SHA-256 Integrity Check
Verify your download against `v1.0.0-SHA256.csv` using PowerShell before running:

```powershell
Get-FileHash .\Axiom-v1.0.0-win-x64.zip -Algorithm SHA256
