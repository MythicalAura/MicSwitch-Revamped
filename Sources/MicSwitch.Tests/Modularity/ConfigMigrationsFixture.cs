using System.Linq;
using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using Moq;
using NUnit.Framework;
using PoeShared.Audio.Models;
using PoeShared.Logging;
using PoeShared.Modularity;
using PoeShared.Scaffolding;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="ConfigMigrations"/> - the config format migrations
    ///     extracted from App.ActualizeConfig (verbatim logic, logger injected).
    /// </summary>
    [TestFixture]
    public class ConfigMigrationsFixture
    {
        private IFluentLog log;

        [SetUp]
        public void SetUp()
        {
            log = typeof(ConfigMigrationsFixture).PrepareLogger();
        }

        private static Mock<IConfigProvider<TConfig>> CreateProvider<TConfig>(TConfig actualConfig)
            where TConfig : IPoeEyeConfig
        {
            var provider = new Mock<IConfigProvider<TConfig>>();
            provider.SetupGet(x => x.ActualConfig).Returns(actualConfig);
            return provider;
        }

        [Test]
        public void ShouldMigrateReversedNotificationIntoTwoStateFormat()
        {
            var config = new MicSwitchConfig
            {
                // the legacy format had On/Off reversed
                Notification = new TwoStateNotification { On = "OnSound", Off = "OffSound" }
            };
            var provider = CreateProvider(config);

            ConfigMigrations.ActualizeMainConfig(log, provider.Object);

            provider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c =>
                c.Notification == null &&
                c.Notifications.On == "OffSound" &&
                c.Notifications.Off == "OnSound")), Times.Once);
        }

        [Test]
        public void ShouldNotSaveMainConfigWhenNotificationIsAlreadyMigrated()
        {
            var provider = CreateProvider(new MicSwitchConfig());

            ConfigMigrations.ActualizeMainConfig(log, provider.Object);

            provider.Verify(x => x.Save(It.IsAny<MicSwitchConfig>()), Times.Never);
        }

        [Test]
        public void ShouldMigrateObsoleteHotkeysIntoHotkeyConfig()
        {
            var mainConfig = new MicSwitchConfig
            {
                MicrophoneHotkey = "F13",
                MicrophoneHotkeyAlt = "F14",
                SuppressHotkey = false,
                MuteMode = MuteMode.PushToTalk
            };
            var mainProvider = CreateProvider(mainConfig);
            var hotkeyProvider = CreateProvider(new MicSwitchHotkeyConfig());

            ConfigMigrations.ActualizeHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            hotkeyProvider.Verify(x => x.Save(It.Is<MicSwitchHotkeyConfig>(c =>
                c.Hotkey != null &&
                c.Hotkey.Key == "F13" &&
                c.Hotkey.AlternativeKey == "F14" &&
                c.Hotkey.Suppress == false &&
                c.MuteMode == MuteMode.PushToTalk)), Times.Once);
            mainProvider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c =>
                c.MicrophoneHotkey == null &&
                c.MicrophoneHotkeyAlt == null &&
                c.SuppressHotkey == null &&
                c.MuteMode == null)), Times.Once);
        }

        [Test]
        public void ShouldNotMigrateHotkeysWhenAllLegacyFieldsAreMissing()
        {
            // The gate checks every legacy field: a config without any of them is up-to-date
            var mainProvider = CreateProvider(new MicSwitchConfig());
            var hotkeyProvider = CreateProvider(new MicSwitchHotkeyConfig());

            ConfigMigrations.ActualizeHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            mainProvider.Verify(x => x.Save(It.IsAny<MicSwitchConfig>()), Times.Never);
            hotkeyProvider.Verify(x => x.Save(It.IsAny<MicSwitchHotkeyConfig>()), Times.Never);
        }

        [Test]
        public void ShouldMigrateHotkeysWhenOnlyGestureIsPresent()
        {
            // A hand-edited config may carry the gesture without the suppress flag: the gate must
            // not strand it (it used to be keyed on the SuppressHotkey sentinel alone)
            var mainConfig = new MicSwitchConfig
            {
                MicrophoneHotkey = "F13"
            };
            var mainProvider = CreateProvider(mainConfig);
            var hotkeyProvider = CreateProvider(new MicSwitchHotkeyConfig());

            ConfigMigrations.ActualizeHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            hotkeyProvider.Verify(x => x.Save(It.Is<MicSwitchHotkeyConfig>(c =>
                c.Hotkey != null &&
                c.Hotkey.Key == "F13" &&
                // no explicit choice was ever stored: the suppress default is off (v0.1.4+)
                c.Hotkey.Suppress == false)), Times.Once);
            mainProvider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c => c.MicrophoneHotkey == null)), Times.Once);
        }

        [Test]
        public void ShouldKeepDefaultMuteModeWhenMainConfigHasNone()
        {
            var mainConfig = new MicSwitchConfig { SuppressHotkey = true };
            var mainProvider = CreateProvider(mainConfig);
            var hotkeyProvider = CreateProvider(new MicSwitchHotkeyConfig());

            ConfigMigrations.ActualizeHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            // MicSwitchHotkeyConfig.MuteMode defaults to ToggleMute; migration must not touch it
            hotkeyProvider.Verify(x => x.Save(It.Is<MicSwitchHotkeyConfig>(c => c.MuteMode == MuteMode.ToggleMute)), Times.Once);
        }

        [Test]
        public void ShouldMigrateObsoleteOverlayIntoOverlayConfig()
        {
            var icon = new byte[] { 1, 2, 3 };
            var mutedIcon = new byte[] { 4, 5 };
            var mainConfig = new MicSwitchConfig
            {
                OverlayBounds = new System.Drawing.Rectangle(10, 20, 300, 400),
                OverlayEnabled = false,
                OverlayOpacity = 0.5f,
                MicrophoneIcon = icon,
                MutedMicrophoneIcon = mutedIcon,
                OverlayLocation = new System.Windows.Point(1, 2),
                OverlaySize = new System.Windows.Size(3, 4)
            };
            var mainProvider = CreateProvider(mainConfig);
            var overlayProvider = CreateProvider(new MicSwitchOverlayConfig());

            ConfigMigrations.ActualizeOverlayConfig(log, mainProvider.Object, overlayProvider.Object);

            // icons are deep-copied by CloneJson, so compare contents, not references
            overlayProvider.Verify(x => x.Save(It.Is<MicSwitchOverlayConfig>(c =>
                c.OverlayBounds == new System.Drawing.Rectangle(10, 20, 300, 400) &&
                c.OverlayVisibilityMode == OverlayVisibilityMode.Never &&
                c.OverlayOpacity == 0.5f &&
                c.MicrophoneIcon.SequenceEqual(icon) &&
                c.MutedMicrophoneIcon.SequenceEqual(mutedIcon))), Times.Once);
            mainProvider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c =>
                c.OverlayBounds == null &&
                c.OverlayEnabled == null &&
                c.OverlayOpacity == null &&
                c.OverlayLocation == null &&
                c.OverlaySize == null &&
                c.MicrophoneIcon == null &&
                c.MutedMicrophoneIcon == null)), Times.Once);
        }

        [Test]
        public void ShouldMapEnabledOverlayToAlwaysVisibility()
        {
            var mainConfig = new MicSwitchConfig
            {
                OverlayBounds = new System.Drawing.Rectangle(),
                OverlayEnabled = true
            };
            var mainProvider = CreateProvider(mainConfig);
            var overlayProvider = CreateProvider(new MicSwitchOverlayConfig());

            ConfigMigrations.ActualizeOverlayConfig(log, mainProvider.Object, overlayProvider.Object);

            overlayProvider.Verify(x => x.Save(It.Is<MicSwitchOverlayConfig>(c => c.OverlayVisibilityMode == OverlayVisibilityMode.Always)), Times.Once);
        }

        [Test]
        public void ShouldMigrateLegacyHotkeysIntoSelectedDeviceBinding()
        {
            var mainConfig = new MicSwitchConfig { MicrophoneLineId = new MMDeviceId("line-1", "Mic 1") };
            var mainProvider = CreateProvider(mainConfig);
            var hotkeyConfig = new MicSwitchHotkeyConfig
            {
                Version = 1,
                Hotkey = new HotkeyConfig { Key = "M", AlternativeKey = "N" },
                HotkeyForToggle = new HotkeyConfig { Key = "T" }
            };
            var hotkeyProvider = CreateProvider(hotkeyConfig);

            ConfigMigrations.ActualizePerDeviceHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            hotkeyProvider.Verify(x => x.Save(It.Is<MicSwitchHotkeyConfig>(c =>
                c.Version == 1 &&
                c.Hotkey == null &&
                c.HotkeyForToggle == null &&
                c.DeviceHotkeys.Count == 1 &&
                c.DeviceHotkeys.ContainsKey("line-1") &&
                c.DeviceHotkeys["line-1"].Hotkey.Key == "M" &&
                c.DeviceHotkeys["line-1"].Hotkey.AlternativeKey == "N" &&
                c.DeviceHotkeys["line-1"].HotkeyForToggle.Key == "T")), Times.Once);
        }

        [Test]
        public void ShouldMigrateLegacyHotkeysIntoAllDevicesBindingWhenSelectionIsEmpty()
        {
            var mainProvider = CreateProvider(new MicSwitchConfig());
            var hotkeyConfig = new MicSwitchHotkeyConfig
            {
                Version = 1,
                Hotkey = new HotkeyConfig { Key = "M" }
            };
            var hotkeyProvider = CreateProvider(hotkeyConfig);

            ConfigMigrations.ActualizePerDeviceHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            hotkeyProvider.Verify(x => x.Save(It.Is<MicSwitchHotkeyConfig>(c =>
                c.Version == 1 &&
                c.DeviceHotkeys.ContainsKey(MMDeviceId.All.LineId) &&
                c.DeviceHotkeys[MMDeviceId.All.LineId].Hotkey.Key == "M")), Times.Once);
        }

        [Test]
        public void ShouldNotMigratePerDeviceHotkeysWhenTopLevelSlotsAreEmpty()
        {
            // The migration is gated on the legacy top-level slots (not on the config version:
            // bumping it without a registered converter would make PoeConfigConverter drop the
            // file's data entirely)
            var mainProvider = CreateProvider(new MicSwitchConfig());
            var hotkeyProvider = CreateProvider(new MicSwitchHotkeyConfig());

            ConfigMigrations.ActualizePerDeviceHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            hotkeyProvider.Verify(x => x.Save(It.IsAny<MicSwitchHotkeyConfig>()), Times.Never);
        }

        [Test]
        public void ShouldNotRemigrateWhenBindingsAlreadyPerDevice()
        {
            // A migrated config (top-level slots cleared, per-device bindings present) stays untouched
            var mainProvider = CreateProvider(new MicSwitchConfig());
            var hotkeyConfig = new MicSwitchHotkeyConfig();
            hotkeyConfig.DeviceHotkeys["line-1"] = new DeviceHotkeyBindings { Hotkey = new HotkeyConfig { Key = "M" } };
            var hotkeyProvider = CreateProvider(hotkeyConfig);

            ConfigMigrations.ActualizePerDeviceHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            hotkeyProvider.Verify(x => x.Save(It.IsAny<MicSwitchHotkeyConfig>()), Times.Never);
        }

        [Test]
        public void ShouldChainLegacyHotkeyMigrationsWhenHotkeyConfigFileIsMissing()
        {
            // Regression: with no hotkey config file yet, the legacy main-config hotkeys used to be
            // stranded in the obsolete top-level field (the per-device migration skipped them)
            var mainConfig = new MicSwitchConfig
            {
                MicrophoneHotkey = "F13",
                SuppressHotkey = true,
                MicrophoneLineId = new MMDeviceId("line-1", "Mic 1")
            };
            var mainProvider = CreateProvider(mainConfig);

            var hotkeyProvider = new Mock<IConfigProvider<MicSwitchHotkeyConfig>>();
            hotkeyProvider.SetupGet(x => x.ActualConfig).Returns(new MicSwitchHotkeyConfig());
            MicSwitchHotkeyConfig savedByLegacyMigration = null;
            hotkeyProvider
                .Setup(x => x.Save(It.IsAny<MicSwitchHotkeyConfig>()))
                .Callback<MicSwitchHotkeyConfig>(c => savedByLegacyMigration = c);

            ConfigMigrations.ActualizeHotkeyConfig(log, mainProvider.Object, hotkeyProvider.Object);

            Assert.That(savedByLegacyMigration, Is.Not.Null);
            Assert.That(savedByLegacyMigration.Hotkey.Key, Is.EqualTo("F13"));

            // the per-device migration now picks up exactly what was just saved
            var migratedProvider = CreateProvider(savedByLegacyMigration);
            ConfigMigrations.ActualizePerDeviceHotkeyConfig(log, mainProvider.Object, migratedProvider.Object);

            migratedProvider.Verify(x => x.Save(It.Is<MicSwitchHotkeyConfig>(c =>
                c.Hotkey == null &&
                c.DeviceHotkeys.ContainsKey("line-1") &&
                c.DeviceHotkeys["line-1"].Hotkey.Key == "F13")), Times.Once);
        }

        [Test]
        public void ShouldNotMigrateOverlayWhenAllLegacyFieldsAreMissing()
        {
            // The gate checks every legacy field: a config without any of them is up-to-date
            var mainProvider = CreateProvider(new MicSwitchConfig());
            var overlayProvider = CreateProvider(new MicSwitchOverlayConfig());

            ConfigMigrations.ActualizeOverlayConfig(log, mainProvider.Object, overlayProvider.Object);

            mainProvider.Verify(x => x.Save(It.IsAny<MicSwitchConfig>()), Times.Never);
            overlayProvider.Verify(x => x.Save(It.IsAny<MicSwitchOverlayConfig>()), Times.Never);
        }

        [Test]
        public void ShouldMigrateOverlayWhenOnlyIconIsPresent()
        {
            // The gate used to be keyed on the OverlayBounds sentinel alone: an icon-only
            // (hand-edited) config would strand the icon forever
            var icon = new byte[] { 1, 2, 3 };
            var mainConfig = new MicSwitchConfig
            {
                MicrophoneIcon = icon
            };
            var mainProvider = CreateProvider(mainConfig);
            var overlayProvider = CreateProvider(new MicSwitchOverlayConfig());

            ConfigMigrations.ActualizeOverlayConfig(log, mainProvider.Object, overlayProvider.Object);

            overlayProvider.Verify(x => x.Save(It.Is<MicSwitchOverlayConfig>(c =>
                c.MicrophoneIcon != null &&
                c.MicrophoneIcon.SequenceEqual(icon))), Times.Once);
            mainProvider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c => c.MicrophoneIcon == null)), Times.Once);
        }

        [Test]
        public void ShouldCopyOverlayLocationAndSizeInsteadOfDroppingThem()
        {
            // The wider gate lets location/size-only configs through: they move into the overlay
            // config as-is instead of being silently cleared
            var mainConfig = new MicSwitchConfig
            {
                OverlayLocation = new System.Windows.Point(100, 200),
                OverlaySize = new System.Windows.Size(300, 100)
            };
            var mainProvider = CreateProvider(mainConfig);
            var overlayProvider = CreateProvider(new MicSwitchOverlayConfig());

            ConfigMigrations.ActualizeOverlayConfig(log, mainProvider.Object, overlayProvider.Object);

            overlayProvider.Verify(x => x.Save(It.Is<MicSwitchOverlayConfig>(c =>
                c.OverlayLocation.HasValue &&
                c.OverlayLocation.Value.Equals(new System.Windows.Point(100, 200)) &&
                c.OverlaySize.HasValue &&
                c.OverlaySize.Value.Equals(new System.Windows.Size(300, 100)))), Times.Once);
            mainProvider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c =>
                c.OverlayLocation == null &&
                c.OverlaySize == null)), Times.Once);
        }

        [Test]
        public void ShouldRepairNullDeviceNotificationsDictionary()
        {
            // Hand-edited configs may carry an explicit null: it is repaired once instead of
            // crashing the per-device save pipeline later on
            var config = new MicSwitchConfig
            {
                DeviceNotifications = null
            };
            var provider = CreateProvider(config);

            ConfigMigrations.ActualizeDeviceNotificationsConfig(log, provider.Object);

            provider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c =>
                c.DeviceNotifications != null &&
                c.DeviceNotifications.Count == 0)), Times.Once);
        }

        [Test]
        public void ShouldNotTouchMainConfigWhenDeviceNotificationsIsPresent()
        {
            // The dictionary is additive (the version is not bumped): a config that already
            // carries one is never rewritten
            var provider = CreateProvider(new MicSwitchConfig());

            ConfigMigrations.ActualizeDeviceNotificationsConfig(log, provider.Object);

            provider.Verify(x => x.Save(It.IsAny<MicSwitchConfig>()), Times.Never);
        }

        [Test]
        public void ShouldKeepGlobalDefaultsWhenRepairingDeviceNotifications()
        {
            var config = new MicSwitchConfig
            {
                Notifications = new TwoStateNotification { On = "MyOn", Off = "MyOff" },
                NotificationVolume = 0.4f,
                DeviceNotifications = null
            };
            var provider = CreateProvider(config);

            ConfigMigrations.ActualizeDeviceNotificationsConfig(log, provider.Object);

            // the global values stay as the defaults for devices without their own entry
            provider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c =>
                c.Notifications.On == "MyOn" &&
                c.Notifications.Off == "MyOff" &&
                c.NotificationVolume == 0.4f &&
                c.DeviceNotifications != null)), Times.Once);
        }
    }
}