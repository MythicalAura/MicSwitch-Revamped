using System.Collections.Generic;
using MicSwitch.MainWindow.Models;
using PoeShared.Audio.Models;
using PoeShared.Logging;
using PoeShared.Modularity;
using PoeShared.Scaffolding;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Configuration format migrations, extracted verbatim from the former
    ///     <c>App.ActualizeConfig</c> overloads so they can be unit-tested:
    ///     <c>App</c> is a WPF <c>Application</c> and cannot be instantiated in tests.
    ///     The logger is a parameter (instead of App's instance <c>Log</c>) because
    ///     <c>IFluentLog</c> cannot be stubbed from the test assembly - App passes
    ///     its own <c>Log</c>, so production log output stays identical.
    /// </summary>
    internal static class ConfigMigrations
    {
        /// <summary>
        ///     Migrates the reversed legacy <see cref="MicSwitchConfig.Notification"/> value
        ///     into the two-state <see cref="MicSwitchConfig.Notifications"/> format.
        /// </summary>
        internal static void ActualizeMainConfig(IFluentLog log, IConfigProvider<MicSwitchConfig> mainConfigProvider)
        {
            log.Debug($"Actualizing configuration format of {mainConfigProvider}");
            var config = mainConfigProvider.ActualConfig.CloneJson();
            if (config.Notification != null)
            {
                config.Notifications = new TwoStateNotification
                {
                    // initial configuration contained reversed values
                    Off = config.Notification.Value.On,
                    On = config.Notification.Value.Off
                };
                config.Notification = null;
                mainConfigProvider.Save(config);
                log.Debug("Config format updated successfully");
            }
            else
            {
                // Do not rewrite the config file on every startup when there is nothing to migrate
                log.Debug("Main configuration is up-to-date");
            }
        }

        /// <summary>
        ///     Migrates the obsolete hotkey fields of the main config
        ///     (<see cref="MicSwitchConfig.MicrophoneHotkey"/> &amp; co.) into <see cref="MicSwitchHotkeyConfig"/>.
        ///     Gated on the presence of ANY legacy field: a hand-edited config may carry only some of
        ///     them (e.g. a gesture without the suppress flag), and gating on a single sentinel would
        ///     strand the rest forever.
        /// </summary>
        internal static void ActualizeHotkeyConfig(IFluentLog log, IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchHotkeyConfig> hotkeyConfigProvider)
        {
            log.Debug($"Actualizing configuration format of {hotkeyConfigProvider}");

            var mainConfig = mainConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.MicrophoneHotkey == null &&
                mainConfig.MicrophoneHotkeyAlt == null &&
                mainConfig.SuppressHotkey == null &&
                mainConfig.MuteMode == null)
            {
                log.Debug("Main configuration is up-to-date");
                return;
            }

            log.Warn($"Main configuration is obsolete, converting to a newer format: {new {mainConfig.MicrophoneHotkey, mainConfig.MicrophoneHotkeyAlt, mainConfig.SuppressHotkey, mainConfig.MuteMode}}");
            var config = hotkeyConfigProvider.ActualConfig.CloneJson();
            config.Hotkey = new HotkeyConfig()
            {
                Key = mainConfig.MicrophoneHotkey,
                AlternativeKey = mainConfig.MicrophoneHotkeyAlt,
                // The suppress default follows the current HotkeyConfig default (off): a legacy file
                // without the flag never carried an explicit choice
                Suppress = mainConfig.SuppressHotkey ?? false
            };
            if (mainConfig.MuteMode != null)
            {
                config.MuteMode = mainConfig.MuteMode.Value;
            }

            hotkeyConfigProvider.Save(config);

            mainConfig.MicrophoneHotkey = null;
            mainConfig.MicrophoneHotkeyAlt = null;
            mainConfig.SuppressHotkey = null;
            mainConfig.MuteMode = null;
            mainConfigProvider.Save(mainConfig);
            log.Debug("Config format updated successfully");
        }

        /// <summary>
        ///     Migrates the obsolete top-level hotkey slots of <see cref="MicSwitchHotkeyConfig"/>
        ///     into the per-device bindings (<see cref="MicSwitchHotkeyConfig.DeviceHotkeys"/>). The
        ///     legacy slots move into the entry of the currently selected microphone - or the
        ///     "All devices" entry when the selection is empty or already "All devices" - so existing
        ///     setups keep behaving exactly as before the upgrade. Gated on the presence of the
        ///     legacy fields (not on the config version: bumping the version without a registered
        ///     converter would make <c>PoeConfigConverter</c> drop the file's data entirely).
        /// </summary>
        internal static void ActualizePerDeviceHotkeyConfig(IFluentLog log, IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchHotkeyConfig> hotkeyConfigProvider)
        {
            log.Debug($"Actualizing per-device hotkey bindings of {hotkeyConfigProvider}");

            var config = hotkeyConfigProvider.ActualConfig.CloneJson();
            if (config.Hotkey == null &&
                config.HotkeyForToggle == null &&
                config.HotkeyForMute == null &&
                config.HotkeyForUnmute == null &&
                config.HotkeyForPushToTalk == null &&
                config.HotkeyForPushToMute == null)
            {
                // Do not rewrite the config file on every startup when there is nothing to migrate
                log.Debug("Hotkey configuration has no legacy top-level bindings, nothing to migrate");
                return;
            }

            var mainConfig = mainConfigProvider.ActualConfig.CloneJson();
            var selected = mainConfig.MicrophoneLineId;
            var targetKey = selected.IsEmpty || selected.LineId == MMDeviceId.All.LineId
                ? MMDeviceId.All.LineId
                : selected.LineId;

            log.Warn($"Hotkey configuration carries legacy top-level bindings, moving them into the per-device bindings of '{targetKey}'");

            // hand-edited configs may carry an explicit null: treat it as empty
            config.DeviceHotkeys ??= new Dictionary<string, DeviceHotkeyBindings>();
            var entry = config.DeviceHotkeys.TryGetValue(targetKey, out var existing) ? existing : new DeviceHotkeyBindings();
            if (config.Hotkey != null)
            {
                entry.Hotkey = config.Hotkey;
            }

            if (config.HotkeyForToggle != null)
            {
                entry.HotkeyForToggle = config.HotkeyForToggle;
            }

            if (config.HotkeyForMute != null)
            {
                entry.HotkeyForMute = config.HotkeyForMute;
            }

            if (config.HotkeyForUnmute != null)
            {
                entry.HotkeyForUnmute = config.HotkeyForUnmute;
            }

            if (config.HotkeyForPushToTalk != null)
            {
                entry.HotkeyForPushToTalk = config.HotkeyForPushToTalk;
            }

            if (config.HotkeyForPushToMute != null)
            {
                entry.HotkeyForPushToMute = config.HotkeyForPushToMute;
            }

            config.DeviceHotkeys[targetKey] = entry;
            config.Hotkey = null;
            config.HotkeyForToggle = null;
            config.HotkeyForMute = null;
            config.HotkeyForUnmute = null;
            config.HotkeyForPushToTalk = null;
            config.HotkeyForPushToMute = null;

            hotkeyConfigProvider.Save(config);
            log.Debug("Hotkey configuration updated successfully");
        }

        /// <summary>
        ///     Repairs the per-device notification settings of the main config
        ///     (<see cref="MicSwitchConfig.DeviceNotifications"/>): the dictionary is additive and
        ///     needs no format version, only hand-edited configs carrying an explicit null are
        ///     replaced with an empty one. The global
        ///     <see cref="MicSwitchConfig.Notifications"/>/<see cref="MicSwitchConfig.NotificationVolume"/>
        ///     values stay as the defaults for devices without their own entry.
        /// </summary>
        internal static void ActualizeDeviceNotificationsConfig(IFluentLog log, IConfigProvider<MicSwitchConfig> mainConfigProvider)
        {
            log.Debug($"Actualizing per-device notification settings of {mainConfigProvider}");

            var config = mainConfigProvider.ActualConfig.CloneJson();
            if (config.DeviceNotifications != null)
            {
                // Do not rewrite the config file on every startup when there is nothing to repair
                log.Debug("Main configuration is up-to-date");
                return;
            }

            log.Warn("Main configuration carries a null per-device notification dictionary, repairing it");
            config.DeviceNotifications = new Dictionary<string, DeviceNotificationSettings>();
            mainConfigProvider.Save(config);
            log.Debug("Main configuration updated successfully");
        }

        /// <summary>
        ///     Migrates the obsolete overlay fields of the main config into <see cref="MicSwitchOverlayConfig"/>.
        ///     Gated on the presence of ANY legacy field: a hand-edited config may carry only some of
        ///     them (e.g. an icon without bounds), and gating on a single sentinel would strand the
        ///     rest forever.
        /// </summary>
        internal static void ActualizeOverlayConfig(IFluentLog log, IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchOverlayConfig> overlayConfigProvider)
        {
            log.Debug($"Actualizing configuration format of {overlayConfigProvider}");

            var mainConfig = mainConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.OverlayBounds == null &&
                mainConfig.OverlayEnabled == null &&
                mainConfig.OverlayOpacity == null &&
                mainConfig.OverlayLocation == null &&
                mainConfig.OverlaySize == null &&
                mainConfig.MicrophoneIcon == null &&
                mainConfig.MutedMicrophoneIcon == null)
            {
                log.Debug("Main configuration is up-to-date");
                return;
            }

            log.Warn($"Main configuration is obsolete, converting to a newer format: {new {mainConfig.OverlayBounds, mainConfig.OverlayEnabled, mainConfig.OverlayOpacity, mainConfig.OverlayLocation, mainConfig.OverlaySize, mainConfig.MicrophoneIcon, mainConfig.MutedMicrophoneIcon}}");
            var config = overlayConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.OverlayBounds != null)
            {
                config.OverlayBounds = mainConfig.OverlayBounds.Value;
            }

            if (mainConfig.OverlayEnabled != null)
            {
                config.OverlayVisibilityMode = mainConfig.OverlayEnabled == false ? OverlayVisibilityMode.Never : OverlayVisibilityMode.Always;
            }

            if (mainConfig.OverlayOpacity != null)
            {
                config.OverlayOpacity = mainConfig.OverlayOpacity.Value;
            }

            // The pre-bounds layout fields move into the overlay config as-is instead of being
            // dropped: the wider gate lets location/size-only configs through
            if (mainConfig.OverlayLocation != null)
            {
                config.OverlayLocation = mainConfig.OverlayLocation.Value;
            }

            if (mainConfig.OverlaySize != null)
            {
                config.OverlaySize = mainConfig.OverlaySize.Value;
            }

            if (mainConfig.MicrophoneIcon != null)
            {
                config.MicrophoneIcon = mainConfig.MicrophoneIcon;
            }

            if (mainConfig.MutedMicrophoneIcon != null)
            {
                config.MutedMicrophoneIcon = mainConfig.MutedMicrophoneIcon;
            }

            overlayConfigProvider.Save(config);

            mainConfig.OverlayBounds = null;
            mainConfig.OverlayEnabled = null;
            mainConfig.OverlayOpacity = null;
            mainConfig.OverlayLocation = null;
            mainConfig.OverlaySize = null;
            mainConfig.MicrophoneIcon = null;
            mainConfig.MutedMicrophoneIcon = null;
            mainConfigProvider.Save(mainConfig);
            log.Debug("Config format updated successfully");
        }
    }
}