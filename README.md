# 🎤 MicSwitch Revamped

[![Build](https://github.com/MythicalAura/MicSwitch-Revamped/actions/workflows/build.yml/badge.svg)](https://github.com/MythicalAura/MicSwitch-Revamped/actions/workflows/build.yml)

<p align="center">
  <img src="assets/micswitch-main-window.png" alt="MicSwitch main settings window" width="600">
</p>

MicSwitch is a lightweight Windows tray app that mutes and unmutes your microphone with a
system-wide hotkey — and it works in **every** app that uses your mic: Discord, TeamSpeak,
in-game chat, voice chats, you name it. No more "you're still unmuted" moments (or the
opposite, being stuck on mute for a whole meeting).

## ✨ What it does

- **One key for all mics** — mute or unmute every microphone on the system at once
- **System-wide hotkeys** — keyboard or mouse buttons, whatever you like
- **Three modes** — toggle mute, push-to-talk, or push-to-mute
- **On-screen overlay** — configurable size and transparency; can show only when muted
- **Sound notifications** — hear when you mute/unmute, with custom audio files
- **Custom icons** — tray and overlay icons are configurable
- **Starts with Windows** — optionally minimized to the tray

## 🚀 What's improved in this version

This is a modernized, actively maintained fork of the original app. In plain terms:

- **Runs on a supported runtime** — upgraded from end-of-life .NET 6 to .NET 10, so security
  updates keep flowing
- **Memory leaks fixed** — the original slowly leaked graphics resources the longer it ran;
  a tray app should live for weeks, and now it can
- **Logs tell the truth** — mute/unmute log entries were swapped around; debugging a mute
  issue no longer misleads you
- **Clean, graceful shutdown** — the app now properly stops its background components
  instead of being killed at exit
- **Automated safety net** — 33 automated tests plus continuous integration on every change,
  so regressions get caught before they reach you
- **Safer development** — an isolated test mode lets you try dev builds without touching
  your installed app's settings (details below)
- **Dependency cleanup** — dead weight removed and vulnerable packages updated where safely
  possible

## 📦 Build and run

> Installers aren't published for this fork yet — building from source takes a couple of
> minutes and produces a ready-to-run app.

1. `git clone https://github.com/MythicalAura/MicSwitch-Revamped.git`
2. `cd MicSwitch-Revamped`
3. `git submodule update --init`
4. `powershell -ExecutionPolicy Bypass -File PatchPropertyBinder.ps1`
5. `InitSymlinks.cmd`
6. `dotnet build Sources/MicSwitch/MicSwitch.csproj`

Run it: `Sources\bin\MicSwitch.exe`.

**Requirements:** Windows 10 x64 or newer and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Notes:
- Step 4 fixes a known build bug in one of the submodules (the script is idempotent and
  explains itself; CI runs it automatically too).
- Debug builds run without an admin prompt, so development and testing never trigger UAC.

## 🧪 Isolated testing mode

You can run a development build without touching an installed release's configuration:

```
MicSwitch.exe -p dev
```

Any profile other than the defaults (`release`/`debug`) enables *isolated mode*:
- Configuration and logs are stored in `%APPDATA%\MicSwitch\<profile>`
- Auto-update and "Run at login" are disabled
- The window title is marked with `[ISOLATED:<profile>]`

Only one instance of MicSwitch runs at a time. When testing an isolated build, close the
installed app first so the two don't compete for the global mute hotkey.

## 📖 For contributors

Much of the app's "invisible" behavior comes from compile-time property notification
weaving and a small reactive binding DSL. Start with [docs/BindingAndWeaving.md](docs/BindingAndWeaving.md).

## 💬 Questions and feedback

Found a bug or have an idea? Open an issue in this repository's
[issue tracker](https://github.com/MythicalAura/MicSwitch-Revamped/issues).

## 🙏 Credits

Based on the original [MicSwitch](https://github.com/iXab3r/MicSwitch) by **Xab3r**.
The upstream project is archived and no longer maintained — this repository is an unofficial,
maintained fork. The original author is formally credited in the [LICENSE](LICENSE) file.
