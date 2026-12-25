namespace MicSwitch.Services
{
    /// <summary>
    ///     Isolated mode detection. When the application is started with a non-default profile
    ///     (-p &lt;name&gt;), it runs isolated from an installed release build:
    ///     - configuration and logs are stored in %APPDATA%\MicSwitch\<profile>
    ///     - system side effects (autostart registration, auto-updater) are disabled
    ///     Note: the single-instance mutex is global (only one MicSwitch runs at a time),
    ///     not profile-scoped - see App.BuildMutexId.
    /// </summary>
    internal static class IsolatedMode
    {
        private static readonly string[] DefaultProfiles = { "release", "debug" };

        public static bool IsIsolated(this IAppArguments appArguments)
        {
            return !string.IsNullOrEmpty(appArguments.Profile)
                   && !DefaultProfiles.Contains(appArguments.Profile, StringComparer.OrdinalIgnoreCase);
        }
    }
}