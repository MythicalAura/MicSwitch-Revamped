using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PoeShared.Logging;

namespace MicSwitch.Services
{
    /// <summary>
    ///     The single-instance gate extracted from <c>App</c>'s static constructor so the
    ///     wait-vs-reject logic can be unit-tested: App is a WPF <c>Application</c> and cannot be
    ///     instantiated in tests. The mutex itself, the mutex id and the "already running" notice
    ///     stay in App; this class owns the acquisition policy.
    /// </summary>
    internal static class SingleInstanceGate
    {
        /// <summary>
        ///     Marker the updater passes when it spawns the successor instance during a restart
        ///     (see PoeShared.Squirrel's ApplicationUpdaterModel): the predecessor exits only after
        ///     spawning, so the two processes briefly overlap. With the marker present, the gate
        ///     waits for the predecessor to release the mutex instead of treating the overlap as
        ///     a duplicate launch.
        /// </summary>
        public const string RestartMarker = "--restarting";

        public static readonly TimeSpan RestartMutexWaitTimeout = TimeSpan.FromSeconds(15);
        public static readonly TimeSpan RestartMutexPollInterval = TimeSpan.FromMilliseconds(250);

        /// <summary>
        ///     True when the command line (exe path first, like <see cref="Environment.GetCommandLineArgs"/>)
        ///     carries the restart marker
        /// </summary>
        public static bool IsRestartRequested(IEnumerable<string> commandLineArgs)
        {
            return commandLineArgs
                .Skip(1)
                .Any(x => string.Equals(x, RestartMarker, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        ///     Acquires the single-instance mutex. A genuine second launch fails fast (zero wait)
        ///     so the "already running" notice appears immediately; a restart waits for the
        ///     predecessor to release the mutex instead of rejecting the brief overlap.
        ///     Throws <see cref="AbandonedMutexException"/> when the previous owner terminated
        ///     without releasing: ownership is granted to the caller anyway, which is exactly what
        ///     a single-instance check wants (App catches it and continues).
        /// </summary>
        public static bool Acquire(
            Mutex mutex,
            bool isRestart,
            IFluentLog log,
            TimeSpan? waitTimeout = null,
            TimeSpan? pollInterval = null)
        {
            if (!isRestart)
            {
                // A genuine second launch must fail fast with the "already running" notice
                return mutex.WaitOne(TimeSpan.Zero);
            }

            // Restart in progress: the predecessor spawned us and is now shutting down, so give it
            // time to release the mutex instead of rejecting the brief overlap
            var timeout = waitTimeout ?? RestartMutexWaitTimeout;
            var interval = pollInterval ?? RestartMutexPollInterval;
            log.Info($"Restart detected - waiting up to {timeout.TotalSeconds:0} s for the predecessor to release the mutex...");
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                if (mutex.WaitOne(interval))
                {
                    return true;
                }
            }

            log.Error("Timed out waiting for the predecessor to release the mutex during restart");
            return false;
        }
    }
}