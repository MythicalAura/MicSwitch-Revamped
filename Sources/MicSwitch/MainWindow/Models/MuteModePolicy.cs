using System;

namespace MicSwitch.MainWindow.Models
{
    /// <summary>
    ///     Pure mute-mode decision logic, extracted from
    ///     <c>MicrophoneControllerViewModel</c> so the state machine can be unit-tested
    ///     without the ViewModel's DI graph. The ViewModel keeps logging and assignment;
    ///     these methods only decide the mute state.
    /// </summary>
    internal static class MuteModePolicy
    {
        /// <summary>
        ///     Mute state to apply when a mute mode becomes active (initial state processing).
        ///     Returns <c>null</c> when no action is needed (e.g. <see cref="MuteMode.ToggleMute"/>
        ///     with <see cref="MicrophoneState.Any"/>).
        /// </summary>
        internal static bool? GetInitialMute(MuteMode mode, MicrophoneState initialState) => mode switch
        {
            MuteMode.PushToTalk => true,
            MuteMode.PushToMute => false,
            MuteMode.ToggleMute when initialState == MicrophoneState.Mute => true,
            MuteMode.ToggleMute when initialState == MicrophoneState.Unmute => false,
            _ => null
        };

        /// <summary>
        ///     Mute state to apply on a hotkey press/release event.
        ///     <see cref="MuteMode.ToggleMute"/> negates the current state - the negation is lifted,
        ///     so a <c>null</c> current state stays <c>null</c> (mirroring the original
        ///     <c>!Controller.Mute</c> assignment). Unsupported modes throw, as before.
        /// </summary>
        internal static bool? GetHotkeyMute(MuteMode mode, bool isActive, bool? currentMute) => mode switch
        {
            MuteMode.PushToTalk => !isActive,
            MuteMode.PushToMute => isActive,
            MuteMode.ToggleMute => !currentMute,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unsupported mute mode")
        };
    }
}