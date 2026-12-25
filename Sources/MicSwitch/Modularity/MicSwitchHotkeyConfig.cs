using MicSwitch.MainWindow.Models;

namespace MicSwitch.Modularity
{
    internal sealed class MicSwitchHotkeyConfig : IPoeEyeConfigVersioned
    {
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings")]
        public HotkeyConfig Hotkey { get; set; }

        public MuteMode MuteMode { get; set; } = MuteMode.ToggleMute;
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings")]
        public HotkeyConfig HotkeyForMute { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings")]
        public HotkeyConfig HotkeyForUnmute { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings")]
        public HotkeyConfig HotkeyForToggle { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings")]
        public HotkeyConfig HotkeyForPushToTalk { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings")]
        public HotkeyConfig HotkeyForPushToMute { get; set; }
        
        public bool EnableAdvancedHotkeys { get; set; }
        
        public MicrophoneState InitialMicrophoneState { get; set; } = MicrophoneState.Any;

        /// <summary>
        ///     Per-device hotkey bindings, keyed by <see cref="PoeShared.Audio.Models.MMDeviceId.LineId"/>
        ///     (the "All devices" pseudo-device uses <see cref="PoeShared.Audio.Models.MMDeviceId.All"/>'s LineId).
        ///     Additive field: the top-level hotkey fields above are migrated into it once on startup.
        /// </summary>
        public Dictionary<string, DeviceHotkeyBindings> DeviceHotkeys { get; set; } = new();
        
        /// <summary>
        ///     Config format version. Do not bump it without registering a
        ///     <c>ConfigMetadataConverter</c> for the old version: on a mismatch
        ///     <c>PoeConfigConverter</c> replaces the file's data with a default instance when no
        ///     converter is found (silent data loss). The per-device migration is gated on the
        ///     presence of the legacy top-level fields instead.
        /// </summary>
        public int Version { get; set; } = 1;
    }
}