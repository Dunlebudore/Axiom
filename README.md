# 源节点 · Axiom **简体中文** | [English](README_EN.md)

![Version](https://img.shields.io/badge/version-v1.0.0-blue)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D6)
![Languages](https://img.shields.io/badge/languages-4%20(zh--CN%20%7C%20zh--TW%20%7C%20en--US%20%7C%20ja--JP)-purple)
![Dependencies](https://img.shields.io/badge/NuGet%20dependencies-0-brightgreen)
![License](https://img.shields.io/badge/license-MIT-green)

**源节点 · Axiom** 是一款面向 Windows 桌面的**本地优先（Local-First）极简效率与硬件遥测中枢**。
全项目坚持**零第三方 NuGet 依赖**，完全基于原生 WPF、.NET BCL 与 Win32 API 构建，致力于在极低资源占用下，将硬件状态、外设电量、邮件待办、AI 额度、热搜资讯与高频小工具收纳于一个安静、克制的桌面窗口中。

---

## 核心功能亮点

* **4 国语言原生热切换（无需重启）**
  * 内置 **简体中文 / 繁體中文 / English / 日本語** 四套内嵌语言资源包（键集合 100% 对齐），首次启动自动匹配系统语言，或在 `⋯ 设置 → 语言 / Language` 中实时热切换主窗、托盘菜单与弹窗，无需重启。
* **原生硬件与外设遥测**
  * 基于原生 Win32 / Core Audio COM / DisplayConfig 实现 CPU、GPU、内存、网速与音频设备监测（1500 ms 稳定采样，不依赖第三方硬件库）。
  * **鼠标真实名称三级回退**：优先联动只读 BatteryHub 型号与电量，其次调用原生 `HidD_GetProductString` / 总线固件名兜底，告别通用的 `HID-compliant mouse`。
  * **外设电量融合**：原生支持 Windows 蓝牙外设电量（`DEVPKEY_Bluetooth_Battery`）与笔记本/UPS 电源状态；30–60 秒低频刷新 + `WM_DEVICECHANGE` 热插拔即时触发，低电量（<20%）自动标黄并推送系统通知。
* **本地优先邮件与自动待办**
  * 原生支持 163 邮箱 **IMAP / POP3 / SMTP** 三协议预设与 SSL 端口自动联动（993 / 995 / 465）。
  * 点击邮件可按需拉取并阅读纯文本正文（剥离 HTML 脚本，拒绝远程图片追踪），正文经 **Windows DPAPI 加密**后仅缓存在本地 `data\mail_cache\`，绝不上传云端。
  * **待办与已完成双分区**：支持手动录入与邮件正文关键词自动提取待办（按 `Message-ID` + 内容哈希去重），勾选即流转至「已完成事项」，支持恢复与清空。
* **Windows 原生系统提醒**
  * 复用托盘图标通过 Win32 `Shell_NotifyIcon` 推送 Windows 10/11 原生右下角通知横幅（Toast），覆盖新邮件待办、待办到期与外设低电量提醒，点击直达主窗。
* **AI 剩余额度只读监测**
  * 顶栏防休眠（`☕`）旁常驻轻量「AI 额度」按钮，采用**点击即刷（15 秒防连点冷却）+ 后台 3–5 分钟低频轮询**。
  * 支持自定义本地 CLI 路径/只读状态文件，并提供刷新失败原因诊断与一键重试。
* **轻资讯与随手工具箱**
  * 2.0 秒非阻塞开场动画并行异步刷新**热搜、游戏、AI** 三类资讯（严格限每类 10 条，遵循联网授权门控）。
  * 内置零依赖工具箱：**字数统计、去格式去换行、离线二维码、多时区对照、Windows 原生离线 OCR 提字、单位换算与文件 SHA-256 校验**。
* **检查更新与双通道反馈**
  * 设置内集成 **GitHub Releases 语义化版本检查**（仅提示并跳转下载，绝不静默覆盖本地程序）。
  * 内置**「问题反馈与建议」**表单，支持一键预填跳转 [GitHub Issues](https://github.com/Dunlebudore/Axiom/issues)，或复制并通过 `mailto:` 邮件兜底反馈至 `hongz_5om3yduaar@aka.yeah.net`。

---

## 三模式极简设计

* **白天 / 黑夜 / 护眼三模式**：全界面（含主窗、设置、首次引导、阅读抽屉与反馈弹窗）统一适配三套克制配色，避免高饱和视觉干扰。
* **无抖动排版**：所有动态数值强制启用等宽数字（`Typography.NumeralAlignment="Tabular"`），顶栏时间与年月日字号、颜色与基线严格统一，并随当前语言自适应日期格式。
* **窄屏自适应与托盘常驻**：窗口宽度低于 `1190px` 时自动触发卡片折行；最小化后托盘图标清晰常驻，悬停查看简短状态，单击一键唤醒。

---

## 可选组件：无线外设电量监控（BatteryHub）

Axiom 原生支持读取 Windows 蓝牙外设电量与系统电池状态，无需安装任何第三方组件。

如需实时显示 **2.4GHz 接收器无线外设**（如无线游戏鼠标、无线键盘）的电量与真实型号，建议前往 GitHub 可选安装开源组件 **BatteryHub（推荐 v1.1.5 及以上版本）**：

* 项目地址：`https://github.com/krisgfx9/Wireless-Device-Battery-Monitor`
* 接入方式：安装并运行 BatteryHub 后，Axiom 将以**纯只读模式**自动检测并同步外设型号与电量；未安装或未运行时对应通道自动隐藏，不影响主程序运行，且本仓库不包含任何 BatteryHub 源码或二进制文件。

---

## 隐私与本地离线声明

1. **首次启动单框统一授权**：首次运行时仅弹出一个引导窗口，自动匹配系统语言并集中由用户自主决定 **天气地区、是否同意联网、是否同意读取本地硬件数据、是否同意读取本地 AI 额度**；默认保持离线，随时可在设置中撤回或修改。
2. **数据不出本机**：无任何遥测、统计埋点或云端同步；邮件缓存、待办与速贴板数据全部保存在程序目录 `data\` 下，敏感缓存使用 Windows DPAPI 本机加密。
3. **凭据零触碰**：AI 额度探测仅调用只读命令或非凭据状态文件，严禁读取任何 `auth.json`、`.env` 或私人密钥文件。

---

## 零第三方依赖构建与运行

### 环境要求
* Windows 10 (1903+) 或 Windows 11（x64）
* [.NET SDK](https://dotnet.microsoft.com/)（与项目目标框架匹配）

### 编译与离线零警告发布

在仓库根目录打开 PowerShell，依次执行以下命令即可零警告构建：

```powershell
# 1. 发布硬件与外设只读采集助手
dotnet publish helper\Sensors.csproj -c Release -o app\helper --no-restore -warnaserror

# 2. 发布主程序
dotnet publish src\Hub.csproj -c Release -o app --no-restore -warnaserror

# 3. 运行内置自检门禁（退出码 0 表示全部断言通过）
Start-Process .\app\Hub.exe -ArgumentList "--check" -Wait -PassThru
```

自检通过后，直接运行 `.\app\Hub.exe` 即可启动。

---

## 反馈与开源协议

* 发现 Bug 或有新功能建议？可直接在软件内 `⋯ 设置 → 问题反馈与建议` 提交，或前往 [GitHub Issues](https://github.com/Dunlebudore/Axiom/issues) 留言，也可邮件反馈至 `hongz_5om3yduaar@aka.yeah.net`。
* 本项目基于 **MIT License** 开源，详见根目录 `LICENSE` 文件。
