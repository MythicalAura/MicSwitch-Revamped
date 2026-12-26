# Changelog

All notable changes to **MicSwitch-Revamped** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.5] - 2026-12-26

### Fixed
- **Notification playback**: sounds now play through the legacy waveOut mapper - the same path the
  preview button uses - instead of starting a WASAPI session, which on some machines resets the
  output device's master volume to full scale and blasts the notification. The volume guard also
  restores the device volume if anything moves it during playback.

## [0.1.4] - 2026-12-26

### Changed
- **Hotkey Suppress** is now off by default for every hotkey slot, and clicking **Reset all**
  restores the Suppress / Ignore-modifiers checkboxes to the defaults as well.

## [0.1.3] - 2026-12-26

### Fixed
- **Updater version display**: update dialogs and status messages now show the public
  x.y.z version instead of the internal four-part numbering (v0.1.2 instead of v0.1.2.0).

## [0.1.2] - 2026-12-26

### Fixed
- **Restart handoff race**: after clicking Restart, the successor instance now
  waits for the single-instance mutex instead of reporting a duplicate launch,
  so the handoff no longer fails while the old instance is still shutting down.
- **Debug-build restart**: debug builds restart themselves instead of the
  elevated launcher stub, which failed with Win32 error 740 when started from
  a non-elevated instance.
- The **"already running"** notice shows the public x.y.z version instead of
  the internal four-part version.

### Changed
- **Bottom actions** are grouped into one centered row (Reset all hotkeys,
  Reset overlay, Unlock/Lock overlay) with a separator above it.
- **Window height** growth is capped at the height where the settings scrollbar
  disappears, so no dead space appears below the content.
- The **title bar** renders the window title in normal case instead of forced
  uppercase.

## [0.1.1] - 2026-12-25

First release of MicSwitch-Revamped.

### Added
- **Per-device configuration**: hotkeys, notification sound and volume, notification
  output device, mute mode, initial microphone state, and modifier suppression can each
  be set per microphone device (config v2). Selecting "All devices" edits the global
  defaults.
- **Core Audio output endpoints**: the notification output-device list now includes
  active Core Audio render endpoints the legacy waveOut API misses, and notifications
  play on them via WASAPI.
- **Isolated testing mode** (`-p <profile>`): run a build with its own config and logs
  under `%APPDATA%` without touching an installed release; the updater and "run at
  login" are disabled and the window title is marked.
- **Strict single-instance**: only one instance runs at a time; a duplicate launch shows
  a friendly notice and exits.
- **DEBUG badge**: debug builds are marked in the title bar.

### Changed
- **.NET 10**: migrated the target framework from .NET 6 to .NET 10 (LTS). .NET 6
  reached end of support on November 12, 2024 and no longer receives security updates,
  so the app now runs on a supported runtime (patched through November 2028).
- The **notification output-device list** hides playback endpoints that mirror a capture
  device (virtual-audio loopbacks named after microphones).
- The error-monitor button is shortened to **Report**.

### Removed
- The **volume control** section and the output-device control feature. Microphone mute,
  microphone volume, and per-device notifications are unaffected.

### Fixed
- **GDI handle leaks** in icon conversion (measured +3000 GDI objects per 1000
  conversions on the old path, 0 on the new one).
- **Device-notification churn**: volume/mute change events now fire only on an actual
  change (previously up to ~40 notifications/second/device).
- **Config-save hygiene**: the main config is rewritten only when a migration actually
  happened, and unchanged writes are skipped.
- **Deadlocks and races** in the per-device config pipelines: config saves are now
  serialized on the UI scheduler (confirmed from a frozen-instance dump).
- **Hotkey config migration**: fixed the chain for a missing v1 file and gated the
  per-device migration on legacy fields so upgrading never drops existing hotkey data.
- Swapped mute-mode log messages; sync semantics when synchronization is disabled;
  exception-safe COM volume/mute getters; startup-manager null guards.
- Main-window move (window-level title-bar drag and system menu).
