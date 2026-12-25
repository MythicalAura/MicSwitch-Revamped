using System;
using MicSwitch.MainWindow.Models;
using NUnit.Framework;
using Shouldly;

namespace MicSwitch.Tests.MainWindow.Models
{
    /// <summary>
    ///     Full truth tables for the mute-mode decision logic extracted from
    ///     <c>MicrophoneControllerViewModel</c> into <see cref="MuteModePolicy"/>.
    ///     Test-case parameters are strings because <see cref="MuteMode"/> /
    ///     <see cref="MicrophoneState"/> are internal (parsed here).
    /// </summary>
    [TestFixture]
    public class MuteModePolicyFixture
    {
        [TestCase("PushToTalk", "Any", true)]
        [TestCase("PushToTalk", "Mute", true)]
        [TestCase("PushToTalk", "Unmute", true)]
        [TestCase("PushToMute", "Any", false)]
        [TestCase("PushToMute", "Mute", false)]
        [TestCase("PushToMute", "Unmute", false)]
        [TestCase("ToggleMute", "Mute", true)]
        [TestCase("ToggleMute", "Unmute", false)]
        [TestCase("ToggleMute", "Any", null)]
        public void GetInitialMuteShouldMatchModeAndInitialState(string modeName, string stateName, bool? expected)
        {
            var mode = Enum.Parse<MuteMode>(modeName);
            var initialState = Enum.Parse<MicrophoneState>(stateName);

            MuteModePolicy.GetInitialMute(mode, initialState).ShouldBe(expected);
        }

        [TestCase("PushToTalk", true, null, false)]
        [TestCase("PushToTalk", false, null, true)]
        [TestCase("PushToMute", true, null, true)]
        [TestCase("PushToMute", false, null, false)]
        [TestCase("ToggleMute", true, true, false)]
        [TestCase("ToggleMute", false, false, true)]
        [TestCase("ToggleMute", true, null, null)]
        [TestCase("ToggleMute", false, null, null)]
        public void GetHotkeyMuteShouldMatchModeAndHotkeyState(string modeName, bool isActive, bool? currentMute, bool? expected)
        {
            var mode = Enum.Parse<MuteMode>(modeName);

            MuteModePolicy.GetHotkeyMute(mode, isActive, currentMute).ShouldBe(expected);
        }

        [Test]
        public void GetHotkeyMuteShouldThrowOnUnsupportedMode()
        {
            Should.Throw<ArgumentOutOfRangeException>(
                () => MuteModePolicy.GetHotkeyMute((MuteMode) 42, true, null));
        }
    }
}