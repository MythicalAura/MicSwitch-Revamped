using PoeShared.Audio.Models;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Per-device notification settings: the mute/un-mute notification sounds, the notification
    ///     volume and the output device of a single microphone device, keyed by
    ///     <see cref="MMDeviceId.LineId"/> in <see cref="MicSwitchConfig.DeviceNotifications"/>.
    ///     Devices without an entry fall back to the global
    ///     <see cref="MicSwitchConfig.Notifications"/>/<see cref="MicSwitchConfig.NotificationVolume"/>/
    ///     <see cref="MicSwitchConfig.OutputDeviceId"/> values, which stay the defaults.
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

        /// <summary>
        ///     The playback device id (WaveOutDevice.Id) the device's notification sounds play on;
        ///     null/empty means "use the global <see cref="MicSwitchConfig.OutputDeviceId"/>"
        /// </summary>
        public string OutputDevice { get; set; }
    }
}
