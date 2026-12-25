using MicSwitch.MainWindow.Models;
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
        /// </summary>
        internal static void ActualizeHotkeyConfig(IFluentLog log, IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchHotkeyConfig> hotkeyConfigProvider)
        {
            log.Debug($"Actualizing configuration format of {hotkeyConfigProvider}");

            var mainConfig = mainConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.SuppressHotkey == null)
            {
                log.Debug("Main configuration is up-to-date");
                return;
            }

            log.Warn($"Main configuration is obsolete, converting to a newer format: {new {mainConfig.MicrophoneHotkey, mainConfig.MicrophoneHotkeyAlt, mainConfig.SuppressHotkey}}");
            var config = hotkeyConfigProvider.ActualConfig.CloneJson();
            config.Hotkey = new HotkeyConfig()
            {
                Key = mainConfig.MicrophoneHotkey,
                AlternativeKey = mainConfig.MicrophoneHotkeyAlt,
                Suppress = mainConfig.SuppressHotkey ?? true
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
        ///     Migrates the obsolete overlay fields of the main config into <see cref="MicSwitchOverlayConfig"/>.
        /// </summary>
        internal static void ActualizeOverlayConfig(IFluentLog log, IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchOverlayConfig> overlayConfigProvider)
        {
            log.Debug($"Actualizing configuration format of {overlayConfigProvider}");

            var mainConfig = mainConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.OverlayBounds == null)
            {
                log.Debug("Main configuration is up-to-date");
                return;
            }

            log.Warn($"Main configuration is obsolete, converting to a newer format: {new {mainConfig.OverlayBounds, mainConfig.OverlayEnabled}}");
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