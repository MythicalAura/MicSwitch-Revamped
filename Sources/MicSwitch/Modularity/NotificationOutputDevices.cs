using System;
using System.Collections.Generic;
using System.Linq;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Device mapping rules for the notification output device list: the legacy waveOut mapper and
    ///     Core Audio do not agree on the set of render endpoints (Windows' device picker uses Core
    ///     Audio), so the selector lists the union of both, and Core Audio-only endpoints are marked
    ///     as not playable via WaveOut (playback falls back to the default waveOut device).
    /// </summary>
    internal static class NotificationOutputDevices
    {
        /// <summary>
        ///     Marker device number for render endpoints that the legacy waveOut mapper does not expose:
        ///     they cannot be targeted via WaveOut. WaveOutDevice.DefaultDevice uses -1 for "the default
        ///     endpoint", real waveOut device numbers start at 1.
        /// </summary>
        public const int CoreAudioOnlyDeviceNumber = 0;

        /// <summary>
        ///     True when a Core Audio render name has no counterpart in the legacy waveOut device list:
        ///     names are prefix-matched in either direction, because waveOut product names are truncated
        ///     ("DELL S2721HGF (NVIDIA High Defi") while Core Audio friendly names are full
        ///     ("DELL S2721HGF (NVIDIA High Definition Audio)").
        /// </summary>
        public static bool IsCoreAudioOnly(string coreAudioDeviceName, IEnumerable<string> waveOutProductNames)
        {
            if (string.IsNullOrWhiteSpace(coreAudioDeviceName))
            {
                return false;
            }

            // An empty (or missing) waveOut list means nothing has a counterpart: every Core Audio
            // endpoint is listed as Core Audio-only
            return !(waveOutProductNames?.Any(product =>
                       !string.IsNullOrWhiteSpace(product) &&
                       (coreAudioDeviceName.StartsWith(product, StringComparison.OrdinalIgnoreCase) ||
                        product.StartsWith(coreAudioDeviceName, StringComparison.OrdinalIgnoreCase)))
                     ?? false);
        }
    }
}