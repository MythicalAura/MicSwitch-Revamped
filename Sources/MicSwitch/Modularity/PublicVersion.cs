using System;

namespace MicSwitch.Modularity
{
    /// <summary>
    ///     Formats a version for public display: x.y.z, dropping a trailing-zero revision so the
    ///     internal four-part assembly numbering never leaks into the UI (0.1.2.0 -> 0.1.2). A
    ///     meaningful revision (non-zero) is kept in full. Shared by the window title, the
    ///     "already running" notice and the updater display.
    /// </summary>
    internal static class PublicVersion
    {
        public static string Format(Version version)
        {
            if (version == null)
            {
                return null;
            }

            return version.Revision == 0
                ? $"{version.Major}.{version.Minor}.{version.Build}"
                : version.ToString();
        }
    }
}
