# Changelog

All notable changes to **MicSwitch-Revamped** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

> GitHub release notes are published from the section matching the version being
> tagged. When you bump `AssemblyVersion` in `Sources/MicSwitch/Properties/AssemblyInfo.cs`
> for a new release, add the matching `## [x.y.z] - YYYY-MM-DD` section here first.

## [0.1.1] - 2026-12-25

First release of the MicSwitch-Revamped fork: a full revamp of the upstream
iXab3r/MicSwitch codebase.

### Added
- **Per-device configuration**: hotkeys, notification sound and volume, notification
  output device, mute mode, initial microphone state, and modifier suppression can each
  be set per microphone device (config v2). Selecting "All devices" edits the global
  defaults.
- **Core Audio output endpoints**: the notification output-device list now includes
  active Core Audio render endpoints the legacy waveOut API misses, and notifications
  play on them via WASAPI.
- **Isolated testing mode** (`-p <profile>`): run a development build with its own
  config and logs under `%APPDATA%` without touching an installed release; the updater
  and "run at login" are disabled and the window title is marked.
- **Strict single-instance**: a duplicate launch shows a friendly notice and exits
  instead of crashing.
- **CI**: GitHub Actions build workflow running the build and tests on every push.
- **Test suite**: first real tests (config migrations, mute-mode policy, device
  controllers, per-device policies); 72 tests.
- **.NET 10**: migrated the app to .NET 10 and refreshed its package references.
- **DEBUG badge**: debug builds are marked in the title bar.
- **Release automation**: every unreleased version pushed to `main` publishes a
  Squirrel release (installer + package + RELEASES) for the in-app updater.

### Changed
- **Renamed** the application to **MicSwitch-Revamped**.
- **Versioning** starts at 0.1.1, shown in the app title.
- **README** rewritten with screenshots and an improvements overview, then polished for
  professional formatting.
- The **notification output-device list** hides playback endpoints that mirror a capture
  device (virtual-audio loopbacks named after microphones).
- **Config saves** are serialized on the UI scheduler to prevent races and deadlocks
  between the per-device pipelines.
- The error-monitor button is shortened to **Report**.

### Removed
- The **volume control** section and the output-device control feature. Microphone mute,
  microphone volume, and per-device notifications are unaffected.
- The broken **DeploymentTools** submodule.

### Fixed
- **GDI handle leaks** in icon conversion (measured +3000 GDI objects per 1000
  conversions on the old path, 0 on the new one).
- **Device-notification churn**: volume/mute change events now fire only on an actual
  change (previously up to ~40 notifications/second/device).
- **Config-save hygiene**: the main config is rewritten only when a migration actually
  happened, and unchanged writes are skipped.
- **Hotkey config migration**: fixed the chain for a missing v1 file and gated the
  per-device migration on legacy fields so upgrading never drops existing hotkey data.
- **Deadlocks and races** in the per-device config pipelines (serialized on the UI
  scheduler; confirmed from a frozen-instance dump).
- Swapped mute-mode log messages; sync semantics when synchronization is disabled;
  exception-safe COM volume/mute getters; startup-manager null guards.
- Main-window move (window-level title-bar drag and system menu).
