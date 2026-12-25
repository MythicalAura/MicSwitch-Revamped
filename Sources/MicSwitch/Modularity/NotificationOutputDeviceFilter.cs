using System;
using System.Collections.Generic;
using System.Linq;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Filter rules for the notification output device list: Windows reports the playback side of
    ///     virtual cables as render endpoints, and some drivers (e.g. Elgato Virtual Audio) name them
    ///     after the capture device they feed ("Microphone (Realtek USB Audio) (Elgato Virtual Audio)"),
    ///     so they look like input devices in the selector. Those capture mirrors are hidden from the
    ///     list; real outputs and the cable input side ("CABLE Input") stay.
    /// </summary>
    internal static class NotificationOutputDeviceFilter
    {
        /// <summary>
        ///     True when the given (playback) device name mirrors a connected capture device: it starts
        ///     with the capture device's name (case-insensitive) and continues with a separator
        ///     ("&lt;capture name&gt; (Elgato Virtual Audio)"). A bare prefix of a longer, unrelated name
        ///     ("Stream Mic" vs "Stream Microphone") is not a mirror, and an exact name match is kept.
        /// </summary>
        public static bool IsCaptureMirror(string deviceName, IEnumerable<string> captureDeviceNames)
        {
            if (string.IsNullOrWhiteSpace(deviceName) || captureDeviceNames == null)
            {
                return false;
            }

            return captureDeviceNames.Any(capture =>
                !string.IsNullOrWhiteSpace(capture) &&
                deviceName.Length > capture.Length &&
                deviceName.StartsWith(capture, StringComparison.OrdinalIgnoreCase) &&
                deviceName[capture.Length] == ' ');
        }
    }
}