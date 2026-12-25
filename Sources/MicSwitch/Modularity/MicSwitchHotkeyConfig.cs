using MicSwitch.MainWindow.Models;

namespace MicSwitch.Modularity
{
    internal sealed class MicSwitchHotkeyConfig : IPoeEyeConfigVersioned
    {
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings (config v2)")]
        public HotkeyConfig Hotkey { get; set; }

        public MuteMode MuteMode { get; set; } = MuteMode.ToggleMute;
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings (config v2)")]
        public HotkeyConfig HotkeyForMute { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings (config v2)")]
        public HotkeyConfig HotkeyForUnmute { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings (config v2)")]
        public HotkeyConfig HotkeyForToggle { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings (config v2)")]
        public HotkeyConfig HotkeyForPushToTalk { get; set; }
        
        [Obsolete("Superseded by the per-device DeviceHotkeys bindings (config v2)")]
        public HotkeyConfig HotkeyForPushToMute { get; set; }
        
        public bool EnableAdvancedHotkeys { get; set; }
        
        public MicrophoneState InitialMicrophoneState { get; set; } = MicrophoneState.Any;

        /// <summary>
        ///     Per-device hotkey bindings, keyed by <see cref="PoeShared.Audio.Models.MMDeviceId.LineId"/>
        ///     (the "All devices" pseudo-device uses <see cref="PoeShared.Audio.Models.MMDeviceId.All"/>'s LineId).
        ///     Introduced with config v2; the top-level hotkey fields above are migrated into it once.
        /// </summary>
        public Dictionary<string, DeviceHotkeyBindings> DeviceHotkeys { get; set; } = new();
        
        public int Version { get; set; } = 2;
    }
}