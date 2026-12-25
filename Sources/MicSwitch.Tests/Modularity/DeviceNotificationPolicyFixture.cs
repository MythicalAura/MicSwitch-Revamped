using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using NUnit.Framework;
using PoeShared.Audio.Models;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="DeviceNotificationPolicy"/> - the resolution rules of the
    ///     per-device notification settings: device entry vs global defaults, the "All devices"
    ///     pseudo-device, and the pruning of entries that duplicate the global defaults.
    /// </summary>
    [TestFixture]
    public class DeviceNotificationPolicyFixture
    {
        private MicSwitchConfig config;

        [SetUp]
        public void SetUp()
        {
            config = new MicSwitchConfig
            {
                Notifications = new TwoStateNotification { On = "Beep300", Off = "Beep750" },
                NotificationVolume = 0.8f
            };
        }

        [Test]
        public void ShouldMirrorGlobalValuesInGetGlobal()
        {
            var global = DeviceNotificationPolicy.GetGlobal(config);

            Assert.That(global.On, Is.EqualTo("Beep300"));
            Assert.That(global.Off, Is.EqualTo("Beep750"));
            Assert.That(global.Volume, Is.EqualTo(0.8f));
        }

        [Test]
        public void ShouldReturnGlobalDefaultsWhenDeviceHasNoEntry()
        {
            var settings = DeviceNotificationPolicy.GetEffective(config, "line-1");

            Assert.That(settings.On, Is.EqualTo("Beep300"));
            Assert.That(settings.Off, Is.EqualTo("Beep750"));
            Assert.That(settings.Volume, Is.EqualTo(0.8f));
        }

        [Test]
        public void ShouldReturnDeviceEntryWhenPresent()
        {
            config.DeviceNotifications["line-1"] = new DeviceNotificationSettings
            {
                On = "MyOn",
                Off = "MyOff",
                Volume = 0.3f
            };

            var settings = DeviceNotificationPolicy.GetEffective(config, "line-1");

            Assert.That(settings.On, Is.EqualTo("MyOn"));
            Assert.That(settings.Off, Is.EqualTo("MyOff"));
            Assert.That(settings.Volume, Is.EqualTo(0.3f));
        }

        [Test]
        public void ShouldResolveGlobalForAllDevicesAndEmptyIds()
        {
            // Even a (hand-edited) entry under a pseudo id must never be used: those selections
            // edit the global values, not a device entry
            config.DeviceNotifications[MMDeviceId.All.LineId] = new DeviceNotificationSettings
            {
                On = "X",
                Off = "Y",
                Volume = 0.1f
            };

            foreach (var lineId in new[] { MMDeviceId.All.LineId, "", null })
            {
                var settings = DeviceNotificationPolicy.GetEffective(config, lineId);
                Assert.That(settings.On, Is.EqualTo("Beep300"), $"lineId: '{lineId}'");
                Assert.That(settings.Volume, Is.EqualTo(0.8f), $"lineId: '{lineId}'");
            }
        }

        [Test]
        public void ShouldTolerateNullDictionary()
        {
            config.DeviceNotifications = null;

            var settings = DeviceNotificationPolicy.GetEffective(config, "line-1");

            Assert.That(settings.On, Is.EqualTo("Beep300"));
        }

        [Test]
        public void ShouldDetectEntriesEqualToGlobalDefaults()
        {
            var equal = new DeviceNotificationSettings { On = "Beep300", Off = "Beep750", Volume = 0.8f };
            Assert.That(DeviceNotificationPolicy.IsGlobalDefault(equal, config), Is.True);
        }

        [Test]
        public void ShouldNotDetectEntriesDifferingFromGlobalDefaults()
        {
            var differentSound = new DeviceNotificationSettings { On = "Beep500", Off = "Beep750", Volume = 0.8f };
            Assert.That(DeviceNotificationPolicy.IsGlobalDefault(differentSound, config), Is.False);

            var differentOffSound = new DeviceNotificationSettings { On = "Beep300", Off = "Beep600", Volume = 0.8f };
            Assert.That(DeviceNotificationPolicy.IsGlobalDefault(differentOffSound, config), Is.False);

            var differentVolume = new DeviceNotificationSettings { On = "Beep300", Off = "Beep750", Volume = 0.5f };
            Assert.That(DeviceNotificationPolicy.IsGlobalDefault(differentVolume, config), Is.False);
        }

        [Test]
        public void ShouldIgnoreVolumeJitterWithinEpsilon()
        {
            // Slider round-trips can produce tiny float differences: an entry within the epsilon
            // of the global volume still counts as the default and gets pruned
            var jitter = new DeviceNotificationSettings { On = "Beep300", Off = "Beep750", Volume = 0.8f + 0.00005f };
            Assert.That(DeviceNotificationPolicy.IsGlobalDefault(jitter, config), Is.True);
        }

        [Test]
        public void ShouldMirrorGlobalOutputDeviceInGetGlobal()
        {
            config.OutputDeviceId = "output-1";

            var global = DeviceNotificationPolicy.GetGlobal(config);

            Assert.That(global.OutputDevice, Is.EqualTo("output-1"));
        }

        [Test]
        public void ShouldResolveOutputDeviceIdPerDevice()
        {
            config.OutputDeviceId = "global-output";
            config.DeviceNotifications["line-1"] = new DeviceNotificationSettings { OutputDevice = "device-output" };
            // An entry saved before the OutputDevice field existed carries null: it must fall back
            // to the global value like a missing entry
            config.DeviceNotifications["line-2"] = new DeviceNotificationSettings();

            Assert.That(DeviceNotificationPolicy.GetOutputDeviceId(config, "line-1"), Is.EqualTo("device-output"));
            Assert.That(DeviceNotificationPolicy.GetOutputDeviceId(config, "line-2"), Is.EqualTo("global-output"));
            Assert.That(DeviceNotificationPolicy.GetOutputDeviceId(config, "line-3"), Is.EqualTo("global-output"));
            // The "All devices"/empty selections edit the global value, never an entry
            Assert.That(DeviceNotificationPolicy.GetOutputDeviceId(config, MMDeviceId.All.LineId), Is.EqualTo("global-output"));
            Assert.That(DeviceNotificationPolicy.GetOutputDeviceId(config, ""), Is.EqualTo("global-output"));
        }

        [Test]
        public void ShouldTreatOutputDeviceDifferenceAsNonDefault()
        {
            config.OutputDeviceId = "global-output";

            var differentOutput = new DeviceNotificationSettings { On = "Beep300", Off = "Beep750", Volume = 0.8f, OutputDevice = "other-output" };
            Assert.That(DeviceNotificationPolicy.IsGlobalDefault(differentOutput, config), Is.False);

            var sameOutput = new DeviceNotificationSettings { On = "Beep300", Off = "Beep750", Volume = 0.8f, OutputDevice = "global-output" };
            Assert.That(DeviceNotificationPolicy.IsGlobalDefault(sameOutput, config), Is.True);
        }
    }
}