# MicSwitch Revamped

[![Build](https://github.com/MythicalAura/MicSwitch-Revamped/actions/workflows/build.yml/badge.svg)](https://github.com/MythicalAura/MicSwitch-Revamped/actions/workflows/build.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20x64-0078D6?logo=windows&logoColor=white)

MicSwitch Revamped is a lightweight Windows tray application that mutes and unmutes the
system microphone through a system-wide hotkey. The mute state applies to every application
that uses the microphone — chat clients, voice apps and games alike — so a single hotkey
keeps everywhere you speak consistently muted or live.

<p align="center">
  <img src="assets/micswitch-main-window.png" alt="MicSwitch main settings window" width="600">
</p>

## ✨ Features

- Mute or unmute every microphone on the system with a single hotkey
- System-wide hotkey support, including mouse buttons
- Three operating modes: toggle mute, push-to-talk and push-to-mute
- Configurable on-screen overlay with adjustable size and transparency
- Mute and unmute sound notifications, with support for custom audio files
- Customizable tray and overlay icons
- Optional start with Windows, minimized to the tray

## 🚀 Improvements over the original

This repository is a modernized, actively maintained fork. Compared with the original
application:

- Upgraded from end-of-life .NET 6 to .NET 10, keeping security updates flowing
- Fixed graphics-resource leaks that grew with uptime
- Corrected inverted mute/unmute log entries
- Graceful shutdown of background components at exit
- 33 automated tests with continuous integration on every change
- Isolated testing mode for development builds (see below)
- Dependency cleanup: dead weight removed and vulnerable packages updated where safe

## 📦 Getting started

Installers are not published for this fork yet; building from source takes a few minutes:

1. `git clone https://github.com/MythicalAura/MicSwitch-Revamped.git`
2. `cd MicSwitch-Revamped`
3. `git submodule update --init`
4. `powershell -ExecutionPolicy Bypass -File PatchPropertyBinder.ps1`
5. `powershell -ExecutionPolicy Bypass -File PatchPoeEyeRestart.ps1`
6. `InitSymlinks.cmd`
7. `dotnet build Sources/MicSwitch/MicSwitch.csproj`

Run the result: `Sources\bin\MicSwitch-Revamped.exe`.

**Requirements:** Windows 10 x64 or later, and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Notes:
- Steps 4-5 apply known fixes to two submodules; the scripts are idempotent and also run in CI.
- Debug builds run without elevation, so development never triggers a UAC prompt.

## 🧪 Isolated testing mode

Development builds can run without touching an installed release's configuration:

```
MicSwitch-Revamped.exe -p dev
```

Any profile other than the defaults (`release`/`debug`) enables isolated mode: configuration
and logs are stored under `%APPDATA%\MicSwitch-Revamped\<profile>`, auto-update and "Run at login"
are disabled, and the window title is marked `[ISOLATED:<profile>]`. Only one instance runs
at a time; close an installed release before testing an isolated build so the two do not
compete for the global hotkey.

## 📖 Contributing

The application's notification and binding machinery is documented in
[docs/BindingAndWeaving.md](docs/BindingAndWeaving.md).

## ⚖️ License and credits

Upstream is archived and carries no license; see [LICENSE](LICENSE) for provenance details.
Based on the original [MicSwitch](https://github.com/iXab3r/MicSwitch) by **Xab3r** — this
repository is an unofficial, maintained fork.

## 💬 Feedback

Open an issue in the [issue tracker](https://github.com/MythicalAura/MicSwitch-Revamped/issues).
