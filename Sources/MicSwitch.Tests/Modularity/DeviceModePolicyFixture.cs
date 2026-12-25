using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using NUnit.Framework;
using PoeShared.Audio.Models;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="DeviceModePolicy"/> - the resolution rules of the per-device
    ///     mute-mode / initial-state overrides: device entry vs global defaults and the
    ///     "All devices"/empty selection semantics.
    /// </summary>
    [TestFixture]
    public class DeviceModePolicyFixture
    {
        private MicSwitchHotkeyConfig config;

        [SetUp]
        public void SetUp()
        {
            config = new MicSwitchHotkeyConfig
            {
                MuteMode = MuteMode.ToggleMute,
                InitialMicrophoneState = MicrophoneState.Any
            };
        }

        [Test]
        public void ShouldReturnGlobalValuesWhenDeviceHasNoEntry()
        {
            Assert.That(DeviceModePolicy.GetMuteMode(config, "line-1"), Is.EqualTo(MuteMode.ToggleMute));
            Assert.That(DeviceModePolicy.GetInitialMicrophoneState(config, "line-1"), Is.EqualTo(MicrophoneState.Any));
        }

        [Test]
        public void ShouldReturnDeviceOverrideWhenPresent()
        {
            config.DeviceHotkeys["line-1"] = new DeviceHotkeyBindings
            {
                MuteMode = MuteMode.PushToTalk,
                InitialMicrophoneState = MicrophoneState.Mute
            };

            Assert.That(DeviceModePolicy.GetMuteMode(config, "line-1"), Is.EqualTo(MuteMode.PushToTalk));
            Assert.That(DeviceModePolicy.GetInitialMicrophoneState(config, "line-1"), Is.EqualTo(MicrophoneState.Mute));
        }

        [Test]
        public void ShouldIgnoreOtherDevicesOverrides()
        {
            config.DeviceHotkeys["line-2"] = new DeviceHotkeyBindings {MuteMode = MuteMode.PushToMute};

            Assert.That(DeviceModePolicy.GetMuteMode(config, "line-1"), Is.EqualTo(MuteMode.ToggleMute));
        }

        [Test]
        public void ShouldResolveGlobalTargetToGlobalValues()
        {
            config.DeviceHotkeys[MMDeviceId.All.LineId] = new DeviceHotkeyBindings {MuteMode = MuteMode.PushToTalk};

            Assert.That(DeviceModePolicy.GetMuteMode(config, MMDeviceId.All.LineId), Is.EqualTo(MuteMode.ToggleMute));
            Assert.That(DeviceModePolicy.GetMuteMode(config, string.Empty), Is.EqualTo(MuteMode.ToggleMute));
        }

        [Test]
        public void ShouldIdentifyGlobalTargets()
        {
            Assert.That(DeviceModePolicy.IsGlobalTarget(string.Empty), Is.True);
            Assert.That(DeviceModePolicy.IsGlobalTarget(MMDeviceId.All.LineId), Is.True);
            Assert.That(DeviceModePolicy.IsGlobalTarget("line-1"), Is.False);
        }
    }
}