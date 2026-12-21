# StageShield for Windows

[English](./README.md) | 简体中文

**StageShield for Windows** 是一款轻量级、无 Electron、零第三方 NuGet 依赖的原生 **.NET 8 WPF + Win32/CoreAudio** 系统托盘演示与隐私防护工具（支持 **Windows 10/11**）。完整 1:1 复刻 macOS 版全部功能，并新增 Windows 独占的**共享屏幕隐身**（`WDA_EXCLUDEFROMCAPTURE`）。

## 核心功能

- **控制中心风格托盘面板**：点击托盘盾牌图标即可一键开关**演讲模式**、**扬声器静音**与**全局硬件麦克风闭麦**（按住 `Alt` 点击托盘图标可直接切换）。
- **多显示器作用范围**：支持净化**所有显示器**或**仅选定的演示屏幕**（隐藏桌面图标并在目标屏幕窗口后铺设深色幕布，保护副屏讲稿不受影响）。
- **隐私应用防护（绿色 = 放行，红色 = 已封锁）**：统一作用于所有红色已封锁进程（WeChat、QQ、Telegram、WhatsApp、Discord、Slack、Outlook、照片、记事本、便笺等），支持三种策略：
  - **共享屏幕隐身（`WDA_EXCLUDEFROMCAPTURE`）**：你自己屏幕上正常可见，但在 Zoom / Teams / Meet 共享画面里完全隐形。
  - **彻底清洁**：静默关闭已封锁应用并拦截意外启动。
  - **保持后台运行**：被误点激活时立即最小化（按住 `Alt` 可临时放行）。
- **纯净任务栏与崩溃恢复**：支持演讲时自动隐藏任务栏；所有改动均写入 `%APPDATA%\StageShield\snapshot.json` 快照，意外退出后下次启动自动恢复。
- **零权限原生 CoreAudio**：通过原生 Windows COM（`IPolicyConfig`）实现扬声器/麦克风静音、安全预设音量以及默认输入输出设备锁定。
- **资源管理器隐私与勿扰**：临时隐藏快速访问中的“最近使用文件 / 常用文件夹”、可选清理跳转列表，并自动屏蔽 Windows 弹窗通知。
- **全局快捷键与自动更新**：独立标签页自由录制全局快捷键（`RegisterHotKey`），默认跟随系统语言（简体中文 / 繁體中文 / English），每 24 小时自动检查 GitHub Releases 更新。

## 本地编译与打包

双击运行 **`一键编译运行.bat`**，或在 PowerShell 中执行：

```powershell
./build.ps1 -Version "1.0.0" -GitHubRepo "1To-5at0sh1/StageShield-for-Windows"
```

推送以 `win-v` 开头的标签（例如 `win-v1.0.0`）会自动触发 `.github/workflows/release-windows.yml` 在 `windows-latest` 云端打包并发布 `.exe`、`.zip`、`.tar.gz` 与 `SHA256SUMS.txt`。
（如需免安装 .NET 8 桌面运行时的单文件版本，运行 `build.ps1` 时加上 `-SelfContained` 参数即可。）

## 开源协议

基于 [MIT License](LICENSE) 开源。
