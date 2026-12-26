using PoeShared.Audio.Models;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Rules shared by the per-device policies about which device selections address the global
    ///     defaults instead of a device-specific entry.
    /// </summary>
    internal static class DeviceSelection
    {
        /// <summary>
        ///     True when the given id names no real device line: an empty id or the "All devices"
        ///     pseudo-device. Such selections edit the global defaults, never a per-device entry.
        /// </summary>
        public static bool IsGlobalTarget(string lineId)
        {
            return string.IsNullOrEmpty(lineId) || lineId == MMDeviceId.All.LineId;
        }
    }
}
