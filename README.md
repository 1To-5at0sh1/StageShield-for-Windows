# StageShield for Windows

English | [简体中文](./README.zh-CN.md)

**StageShield for Windows** is a lightweight, zero-Electron, zero-NuGet native **.NET 8 WPF + Win32/CoreAudio** system-tray presentation & privacy shield for **Windows 10/11**—a full 1:1 counterpart to StageShield for macOS, plus Windows-exclusive **Screen-Share Invisibility** (`WDA_EXCLUDEFROMCAPTURE`).

## Features

- **Control Center-Style Tray Popover**: Click the tray shield icon to toggle **Presentation Mode**, **Speaker Mute**, and **Global Hardware Mic Mute** (`Alt`+click toggles immediately).
- **Multi-Monitor Scope**: Clean **All Displays** or **Selected Display Only** (hides desktop icons + places a clean dark backdrop behind apps on target screens while keeping speaker notes untouched on secondary monitors).
- **Private App Shield (Green = Allowed, Red = Blocked)**: Applies uniformly to all blocked processes (WeChat, QQ, Telegram, WhatsApp, Discord, Slack, Outlook, Photos, Notepad, Sticky Notes, etc.) with three strategies:
  - **Screen-Share Invisible (`WDA_EXCLUDEFROMCAPTURE`)**: You see the app normally on your own screen while Zoom/Teams/Meet viewers see nothing.
  - **Strict Clean**: Closes blocked apps and guards against accidental launches.
  - **Keep Running**: Minimizes blocked apps immediately on focus (`Alt` bypasses once).
- **Clean Taskbar & Crash Recovery**: Optional taskbar auto-hide during presentations; snapshots every changed setting to `%APPDATA%\StageShield\snapshot.json` for automatic crash recovery.
- **Zero-Permission Native CoreAudio**: Enumerates speakers/microphones, toggles mute, applies preset safe volume, and locks default output/input devices via native Windows COM (`IPolicyConfig`).
- **Explorer Privacy & Focus / DND**: Temporarily hides Quick Access `Recent` / `Frequent` items, optionally clears Jump List history, and suppresses Windows toast notifications.
- **Custom Global Hotkeys & Auto-Updates**: Record global hotkeys (`RegisterHotKey`), auto-follow system language (`en`, `zh-Hans`, `zh-Hant`), and check GitHub Releases automatically every 24 hours.

## Build & Run

Double-click **`一键编译运行.bat`**, or run in PowerShell:

```powershell
./build.ps1 -Version "1.0.0" -GitHubRepo "1To-5at0sh1/StageShield-for-Windows"
```

Pushing a tag starting with `win-v` (e.g., `win-v1.0.0`) triggers `.github/workflows/release-windows.yml` on `windows-latest` to build and publish `.exe`, `.zip`, `.tar.gz`, and `SHA256SUMS.txt` automatically.
*(Note: pass `-SelfContained` to `build.ps1` if you want users to run without installing the .NET 8 Desktop Runtime.)*

## License

Released under the [MIT License](LICENSE).
