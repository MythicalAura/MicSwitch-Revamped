using MicSwitch.MainWindow.Models;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Resolution rules for the per-device mute-mode and initial-state overrides: the device's
    ///     own entry wins, the global config values are the defaults for devices without an
    ///     override (and for the "All devices"/empty selection, which has no entries of its own).
    /// </summary>
    internal static class DeviceModePolicy
    {
        /// <summary>
        ///     True when the given id names no real device line: an empty id or the "All devices"
        ///     pseudo-device. Such selections edit the global defaults, never a per-device entry.
        ///     Delegates to the shared <see cref="DeviceSelection"/> rule.
        /// </summary>
        public static bool IsGlobalTarget(string lineId)
        {
            return DeviceSelection.IsGlobalTarget(lineId);
        }

        /// <summary>
        ///     The mute mode in effect for a device: its own override when present, the global
        ///     <see cref="MicSwitchHotkeyConfig.MuteMode"/> otherwise
        /// </summary>
        public static MuteMode GetMuteMode(MicSwitchHotkeyConfig config, string lineId)
        {
            if (!IsGlobalTarget(lineId) &&
                config.DeviceHotkeys != null &&
                config.DeviceHotkeys.TryGetValue(lineId, out var entry) &&
                entry?.MuteMode.HasValue == true)
            {
                return entry.MuteMode.Value;
            }

            return config.MuteMode;
        }

        /// <summary>
        ///     The initial microphone state in effect for a device: its own override when present,
        ///     the global <see cref="MicSwitchHotkeyConfig.InitialMicrophoneState"/> otherwise
        /// </summary>
        public static MicrophoneState GetInitialMicrophoneState(MicSwitchHotkeyConfig config, string lineId)
        {
            if (!IsGlobalTarget(lineId) &&
                config.DeviceHotkeys != null &&
                config.DeviceHotkeys.TryGetValue(lineId, out var entry) &&
                entry?.InitialMicrophoneState.HasValue == true)
            {
                return entry.InitialMicrophoneState.Value;
            }

            return config.InitialMicrophoneState;
        }
    }
}