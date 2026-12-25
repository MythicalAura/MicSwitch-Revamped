using MicSwitch.MainWindow.Models;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Per-device hotkey bindings: one entry per microphone device, keyed by
    ///     <see cref="PoeShared.Audio.Models.MMDeviceId.LineId"/> in
    ///     <see cref="MicSwitchHotkeyConfig.DeviceHotkeys"/>. Each slot mirrors the legacy
    ///     top-level hotkey fields, so every device (and the "All devices" pseudo-device) gets
    ///     its own primary and additional hotkeys.
    /// </summary>
    internal sealed class DeviceHotkeyBindings
    {
        public HotkeyConfig Hotkey { get; set; } = new();

        public HotkeyConfig HotkeyForToggle { get; set; } = new();

        public HotkeyConfig HotkeyForMute { get; set; } = new();

        public HotkeyConfig HotkeyForUnmute { get; set; } = new();

        public HotkeyConfig HotkeyForPushToTalk { get; set; } = new();

        public HotkeyConfig HotkeyForPushToMute { get; set; } = new();

        /// <summary>
        ///     Per-device override of the global mute mode; null means "use the global value"
        /// </summary>
        public MuteMode? MuteMode { get; set; }

        /// <summary>
        ///     Per-device override of the global initial microphone state; null means "use the global value"
        /// </summary>
        public MicrophoneState? InitialMicrophoneState { get; set; }
    }
}
