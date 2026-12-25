using System.Collections.ObjectModel;
using PoeShared.Squirrel.Core;
using PoeShared.Squirrel.Updater;
using Squirrel;

namespace MicSwitch.Prism
{
    /// <summary>
    ///     No-op updater used in isolated mode (custom profile), so a development instance never
    ///     checks for updates, applies releases or restarts through the installed application's launcher
    ///     (%LOCALAPPDATA%\MicSwitch), which is shared regardless of profile.
    /// </summary>
    internal sealed class DisabledApplicationUpdaterViewModel : DisposableReactiveObject, IApplicationUpdaterViewModel
    {
        private static readonly IFluentLog Log = typeof(DisabledApplicationUpdaterViewModel).PrepareLogger();

        public DisabledApplicationUpdaterViewModel()
        {
            var message = "Updater is disabled in isolated mode";
            CheckForUpdatesCommand = CommandWrapper.Create(() => Log.Warn(message));
            RestartCommand = CommandWrapper.Create(() => Log.Warn(message));
            ApplyUpdateCommand = CommandWrapper.Create(() => Log.Warn(message));
            ShowUpdaterCommand = CommandWrapper.Create(() => Log.Warn(message));
            OpenUri = CommandWrapper.Create<object>(arg => Commands.OpenUri.Execute(arg));
            UpdateSource = new UpdateSourceInfo
            {
                Id = "disabled",
                Name = message,
                Uris = Array.Empty<string>()
            };
        }

        public CommandWrapper CheckForUpdatesCommand { get; }

        public CommandWrapper RestartCommand { get; }

        public CommandWrapper ApplyUpdateCommand { get; }

        public CommandWrapper ShowUpdaterCommand { get; }

        public bool IsInErrorStatus => false;

        public string StatusText => "Updater is disabled in isolated mode";

        public int ProgressPercent => 0;

        public bool IsOpen { get; set; }

        public bool IsBusy => false;

        public UpdateSourceInfo UpdateSource { get; }

        public Version LatestAppliedVersion => new Version(0, 0, 0, 0);

        public Version LatestVersion => null;

        public IPoeUpdateInfo LatestUpdate => null;

        public ReadOnlyObservableCollection<IReleaseEntry> AvailableReleases { get; } = new(new ObservableCollection<IReleaseEntry>());

        public bool CheckForUpdates { get; set; }

        public CommandWrapper OpenUri { get; }

        public FileInfo LauncherExecutable => new FileInfo(Environment.ProcessPath);

        public Task PrepareForceUpdate(IReleaseEntry targetRelease) => Task.CompletedTask;
    }
}