using System;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Resolution rules for the per-device notification settings: the effective settings of a
    ///     device are its own entry or the global defaults when it has none, and an entry that
    ///     merely duplicates the global defaults is not worth storing.
    /// </summary>
    internal static class DeviceNotificationPolicy
    {
        private const float VolumeEpsilon = 0.0001f;

        /// <summary>
        ///     Global defaults (<see cref="MicSwitchConfig.Notifications"/> + <see cref="MicSwitchConfig.NotificationVolume"/>)
        ///     shaped as a settings entry
        /// </summary>
        public static DeviceNotificationSettings GetGlobal(MicSwitchConfig config)
        {
            return new DeviceNotificationSettings
            {
                On = config.Notifications.On,
                Off = config.Notifications.Off,
                Volume = config.NotificationVolume,
                OutputDevice = config.OutputDeviceId
            };
        }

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
        ///     The settings actually in effect for a device: its own entry when present, the
        ///     global defaults otherwise. The "All devices" pseudo-device and empty ids have no
        ///     entries of their own and always resolve to the global defaults.
        /// </summary>
        public static DeviceNotificationSettings GetEffective(MicSwitchConfig config, string lineId)
        {
            if (!IsGlobalTarget(lineId) &&
                config.DeviceNotifications != null &&
                config.DeviceNotifications.TryGetValue(lineId, out var entry) &&
                entry != null)
            {
                return entry;
            }

            return GetGlobal(config);
        }

        /// <summary>
        ///     The output device id in effect for a device: its own entry's override when present,
        ///     the global <see cref="MicSwitchConfig.OutputDeviceId"/> otherwise. Entries saved before
        ///     the field existed carry null and fall back to the global value like a missing entry.
        /// </summary>
        public static string GetOutputDeviceId(MicSwitchConfig config, string lineId)
        {
            if (!IsGlobalTarget(lineId) &&
                config.DeviceNotifications != null &&
                config.DeviceNotifications.TryGetValue(lineId, out var entry) &&
                !string.IsNullOrWhiteSpace(entry?.OutputDevice))
            {
                return entry.OutputDevice;
            }

            return config.OutputDeviceId;
        }

        /// <summary>
        ///     True when the entry carries no value beyond the global defaults - such entries are
        ///     dropped on save instead of accumulating inert records
        /// </summary>
        public static bool IsGlobalDefault(DeviceNotificationSettings settings, MicSwitchConfig config)
        {
            var global = GetGlobal(config);
            return string.Equals(settings.On, global.On, StringComparison.Ordinal) &&
                   string.Equals(settings.Off, global.Off, StringComparison.Ordinal) &&
                   Math.Abs(settings.Volume - global.Volume) < VolumeEpsilon &&
                   string.Equals(settings.OutputDevice, global.OutputDevice, StringComparison.Ordinal);
        }
    }
}
