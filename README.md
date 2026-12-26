# MicSwitch-Revamped

[![Build](https://github.com/MythicalAura/MicSwitch-Revamped/actions/workflows/build.yml/badge.svg)](https://github.com/MythicalAura/MicSwitch-Revamped/actions/workflows/build.yml)
[![Version](https://img.shields.io/github/v/release/MythicalAura/MicSwitch-Revamped?label=version&color=blue)](https://github.com/MythicalAura/MicSwitch-Revamped/releases/latest)
![Downloads](https://img.shields.io/github/downloads/MythicalAura/MicSwitch-Revamped/total)
![Last commit](https://img.shields.io/github/last-commit/MythicalAura/MicSwitch-Revamped)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20x64-0078D6?logo=windows&logoColor=white)
![License](https://img.shields.io/badge/license-AGPL--3.0-blue)

MicSwitch-Revamped is a lightweight Windows tray application that mutes & unmutes each
microphone through system-wide hotkeys. The mute state applies to every application
that uses the microphone — chat clients, voice apps and games alike — so a single hotkey
keeps everywhere you speak consistently muted or live.

<p align="center">
  <img src="assets/micswitch-main-window.png" alt="MicSwitch main settings window" width="600">
</p>

## ✨ Features

- Mute or unmute every microphone on the system with a single hotkey, or configure each
  microphone device individually; "All devices" edits the global defaults
- System-wide hotkey support, including mouse buttons, with a primary and additional hotkeys
- Operating modes: toggle mute, push-to-talk and push-to-mute, with additional hotkeys
  exposing explicit toggle / mute / unmute / push-to-talk / push-to-mute actions
- Initial microphone state on startup: do not change, mute or unmute
- Modifier handling per hotkey: suppress or ignore modifier keys
- Per-device configuration: hotkeys, notification sounds, notification volume and output
  device, mute mode, initial state and modifier suppression
- Mute and unmute sound notifications with custom audio files, a test button and its own
  volume control
- Notification playback on Core Audio render endpoints via WASAPI, with a selectable
  output device
- Microphone volume control
- Configurable on-screen overlay (always, when muted, when unmuted or hidden) with
  per-state icons and a reset action
- Customizable tray and overlay icons
- Minimize on close, run at start and start-minimized options
- Check for updates directly from GitHub
- Strict single-instance: a duplicate launch shows a friendly notice and exits
- Isolated testing mode for development builds (see below)

## 🚀 Improvements over the original

This repository is a modernized, actively maintained fork. Compared with the original
application:

- Upgraded from end-of-life .NET 6 to .NET 10 (LTS), keeping security updates flowing
- Fixed graphics-resource (GDI handle) leaks that grew with uptime
- Fixed device-notification churn: volume/mute change events now fire only on an actual
  change instead of up to ~40 notifications per second per device
- Fixed deadlocks and races in the per-device config pipelines; config saves are
  serialized and unchanged writes are skipped
- Fixed the hotkey config migration chain so upgrading never drops existing hotkey data
- Fixed the restart handoff: the successor instance waits for the single-instance mutex
  instead of reporting a duplicate launch, and debug builds restart themselves instead of
  the elevated launcher stub (which failed unelevated with Win32 error 740)
- Dependency cleanup: dead weight removed and vulnerable packages updated where safe
- 72 automated tests with continuous integration on every change and every dev branch

## 📦 Getting started

Prebuilt installers are published on the [Releases page](https://github.com/MythicalAura/MicSwitch-Revamped/releases)
(`MicSwitch-RevampedSetup.<version>.exe`, per-user install, no admin rights required). The
in-app updater picks up releases automatically; you can also update manually by running the
new Setup.exe.

Building from source takes a few minutes:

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

## ⚖️ License

The fork maintainer's contributions to this repository are licensed under the **GNU Affero
General Public License v3.0** — see [LICENSE](LICENSE) for the full text. In short: anyone
distributing a build that includes this code, or running a modified version as a network
service, must provide the complete corresponding source code under the same license.

The upstream project is archived and carries no license; all rights to the original code
remain with its author. Provenance, attribution and bundled third-party notices are
documented in [NOTICE.md](NOTICE.md).

## 💬 Feedback

Open an issue in the [issue tracker](https://github.com/MythicalAura/MicSwitch-Revamped/issues).

## 🙏 Credits

- Original author: **Dmitry Farafonov (Xab3r)** — [MicSwitch](https://github.com/iXab3r/MicSwitch)
- Fork maintainer: **MythicalAura** — [MicSwitch-Revamped](https://github.com/MythicalAura/MicSwitch-Revamped)
