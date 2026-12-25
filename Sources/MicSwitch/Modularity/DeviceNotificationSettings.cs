using PoeShared.Audio.Models;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Per-device notification settings: the mute/un-mute notification sounds and the
    ///     notification volume of a single microphone device, keyed by
    ///     <see cref="MMDeviceId.LineId"/> in <see cref="MicSwitchConfig.DeviceNotifications"/>.
    ///     Devices without an entry fall back to the global
    ///     <see cref="MicSwitchConfig.Notifications"/>/<see cref="MicSwitchConfig.NotificationVolume"/>
    ///     values, which stay the defaults.
    /// </summary>
    internal sealed class DeviceNotificationSettings
    {
        /// <summary>
        ///     Sound played when the device becomes un-muted (mirrors <see cref="MicSwitch.MainWindow.Models.TwoStateNotification.On"/>)
        /// </summary>
        public string On { get; set; }

        /// <summary>
        ///     Sound played when the device becomes muted (mirrors <see cref="MicSwitch.MainWindow.Models.TwoStateNotification.Off"/>)
        /// </summary>
        public string Off { get; set; }

        public float Volume { get; set; } = 1;
    }
}
