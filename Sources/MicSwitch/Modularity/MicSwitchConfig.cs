using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using MicSwitch.MainWindow.Models;
using Newtonsoft.Json;
using PoeShared.Audio.Models;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MicSwitch.Modularity
{
    internal sealed class MicSwitchConfig : IPoeEyeConfigVersioned
    {
        public bool StartMinimized { get; set; }

        public MMDeviceId MicrophoneLineId { get; set; }
        
        public string OutputDeviceId { get; set; }
        
        public bool MinimizeOnClose { get; set; } = true;
        
        public bool VolumeControlEnabled { get; set; } = false;
        
        public float? Volume { get; set; }
        
        public Rect? MainWindowBounds { get; set; }

        [Obsolete("Replaced with Notifications")]
        public TwoStateNotification? Notification { get; set; }
        
        /// <summary>
        ///     The global notification sounds. A non-nullable value type: Json.NET rejects an explicit
        ///     JSON null for it by default (the whole config load fails and falls back to defaults), so
        ///     the null-tolerant handling keeps the initializer's defaults instead of losing the file.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public TwoStateNotification Notifications { get; set; } = new TwoStateNotification
        {
            On = "Beep300",
            Off = "Beep750"
        };

        public float NotificationVolume { get; set; } = 1;

        /// <summary>
        ///     Per-device notification sounds and volume, keyed by
        ///     <see cref="PoeShared.Audio.Models.MMDeviceId.LineId"/>. Additive field: older config
        ///     files simply deserialize without it (the empty dictionary default applies).
        ///     The global <see cref="Notifications"/>/<see cref="NotificationVolume"/> values above
        ///     stay as the defaults for devices without their own entry.
        /// </summary>
        public Dictionary<string, DeviceNotificationSettings> DeviceNotifications { get; set; } = new();
        
        [Obsolete("Replaced with MicSwitchHotkeyConfig")]
        public MuteMode? MuteMode { get; set; }
        
        [Obsolete("Replaced with MicSwitchHotkeyConfig")]
        public bool? SuppressHotkey { get; set; }
        
        [Obsolete("Replaced with MicSwitchHotkeyConfig")]
        public string MicrophoneHotkey { get; set; }

        [Obsolete("Replaced with MicSwitchHotkeyConfig")]
        public string MicrophoneHotkeyAlt { get; set; }

        [Obsolete("Replaced with OverlayConfig")]
        public Point? OverlayLocation { get; set; }

        [Obsolete("Replaced with OverlayConfig")]
        public Size? OverlaySize { get; set; }

        [Obsolete("Replaced with OverlayConfig")]
        public Rectangle? OverlayBounds { get; set; }

        [Obsolete("Replaced with OverlayConfig")]
        public float? OverlayOpacity { get; set; }

        [Obsolete("Replaced with OverlayVisibilityMode")]
        public bool? OverlayEnabled { get; set; }

        [Obsolete("Replaced with OverlayVisibilityMode")]
        public byte[] MutedMicrophoneIcon { get; set; }
        
        [Obsolete("Replaced with OverlayVisibilityMode")]
        public byte[] MicrophoneIcon { get; set; }

        /// <summary>
        ///     Config format version. Do not bump it without registering a
        ///     <c>ConfigMetadataConverter</c> for the old version: on a mismatch
        ///     <c>PoeConfigConverter</c> replaces the file's data with a default instance when no
        ///     converter is found (silent data loss). Additive fields are versionless by design -
        ///     deserializing an older file keeps the property initializers for the missing fields.
        /// </summary>
        public int Version { get; set; } = 1;
    }
}