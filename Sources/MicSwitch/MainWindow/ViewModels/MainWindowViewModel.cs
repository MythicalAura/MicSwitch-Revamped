using System.ComponentModel;
using System.Drawing;
using System.Windows;
using System.Windows.Input;
using MaterialDesignColors;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;
using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using MicSwitch.Services;
using Newtonsoft.Json;
using PoeShared.Audio.Services;
using PoeShared.Squirrel.Updater;
using Application = System.Windows.Application;
using Size = System.Windows.Size;

namespace MicSwitch.MainWindow.ViewModels
{
    internal class MainWindowViewModel : DisposableReactiveObject, IMainWindowViewModel
    {
        private static readonly IFluentLog Log = typeof(MainWindowViewModel).PrepareLogger();

        private static readonly TimeSpan ConfigThrottlingTimeout = TimeSpan.FromMilliseconds(250);
        private static readonly string ExplorerExecutablePath = Environment.ExpandEnvironmentVariables(@"%WINDIR%\explorer.exe");
        private static readonly Process CurrentProcess = Process.GetCurrentProcess();
        
        private readonly IWindowTracker mainWindowTracker;
        private readonly IConfigProvider<MicSwitchConfig> configProvider;
        private readonly IConfigProvider<MicSwitchOverlayConfig> overlayConfigProvider;
        private readonly IAudioNotificationsManager notificationsManager;
        private readonly INotificationSoundPlayer soundPlayer;
        private readonly IWindowViewController viewController;
        private readonly IRandomNumberGenerator rng;

        private readonly IStartupManager startupManager;
        private readonly IAppArguments appArguments;
        private readonly IApplicationAccessor applicationAccessor;

        // Guards the save path while the notification UI is being reloaded after a device switch
        // or a config save, so reloading never feeds back into a config write
        private bool reloadingNotifications;

        private static readonly Binder<MainWindowViewModel> Binder = new();

        static MainWindowViewModel()
        {
            Binder.Bind(x => x.MicrophoneController.Controller).To(x => x.Overlay.MicrophoneDeviceController);
            Binder.Bind(x => x.MicrophoneController.Controller).To(x => x.ImageProvider.MicrophoneDeviceController);
        }
        
        public MainWindowViewModel(
            IAppArguments appArguments,
            IApplicationAccessor applicationAccessor,
            IFactory<IStartupManager, StartupManagerArgs> startupManagerFactory,
            IMicSwitchOverlayViewModel overlay,
            IMicrophoneControllerViewModel microphoneController,
            IOverlayWindowController overlayWindowController,
            IWaveOutDeviceSelectorViewModel waveOutDeviceSelector,
            IFactory<IAudioNotificationSelectorViewModel> audioSelectorFactory,
            IApplicationUpdaterViewModel appUpdater,
            [Dependency(WellKnownWindows.MainWindow)] IWindowTracker mainWindowTracker,
            IConfigProvider<MicSwitchConfig> configProvider,
            IConfigProvider<MicSwitchOverlayConfig> overlayConfigProvider,
            IImageProvider imageProvider,
            IErrorMonitorViewModel errorMonitor,
            IAudioNotificationsManager notificationsManager,
            INotificationSoundPlayer soundPlayer,
            IWindowViewController viewController,
            IRandomNumberGenerator rng,
            [Dependency(WellKnownSchedulers.UI)] IScheduler uiScheduler)
        {
            Title = $"{(appArguments.IsDebugMode ? "[D] " : string.Empty)}{(appArguments.IsIsolated() ? $"[ISOLATED:{appArguments.Profile}] " : string.Empty)}{appArguments.AppName} v{FormatVersion(appArguments.Version)}";

            this.appArguments = appArguments;
            this.applicationAccessor = applicationAccessor;
            this.mainWindowTracker = mainWindowTracker;
            this.configProvider = configProvider;
            this.overlayConfigProvider = overlayConfigProvider;
            this.notificationsManager = notificationsManager;
            this.soundPlayer = soundPlayer;
            this.viewController = viewController;
            this.rng = rng;

            MicrophoneController = microphoneController.AddTo(Anchors);
            ApplicationUpdater = appUpdater.AddTo(Anchors);
            WaveOutDeviceSelector = waveOutDeviceSelector;
            ImageProvider = imageProvider;
            ErrorMonitor = errorMonitor;
            AudioSelectorWhenMuted = audioSelectorFactory.Create().AddTo(Anchors);
            AudioSelectorWhenUnmuted = audioSelectorFactory.Create().AddTo(Anchors);
            WindowState = WindowState.Minimized;
            Overlay = overlay.AddTo(Anchors);

            try
            {
                var startupManagerArgs = new StartupManagerArgs
                {
                    UniqueAppName = $"{appArguments.AppName}{(appArguments.IsDebugMode ? "-debug" : string.Empty)}",
                    ExecutablePath = appUpdater.LauncherExecutable.FullName,
                    CommandLineArgs = appArguments.StartupArgs,
                    AutostartFlag = appArguments.AutostartFlag
                };
                this.startupManager = startupManagerFactory.Create(startupManagerArgs);
            }
            catch (Exception e)
            {
                Log.Warn("Failed to initialize startup manager", e);
            }

            this.RaiseWhenSourceValue(x => x.IsActive, mainWindowTracker, x => x.IsActive, uiScheduler).AddTo(Anchors);
            if (startupManager != null)
            {
                this.RaiseWhenSourceValue(x => x.RunAtLogin, startupManager, x => x.IsRegistered, uiScheduler).AddTo(Anchors);
            }
            this.RaiseWhenSourceValue(x => x.ShowOverlaySettings, Overlay, x => x.OverlayVisibilityMode).AddTo(Anchors);

            this.WhenAnyValue(x => x.AudioNotificationVolume)
                .Subscribe(x =>
                {
                    AudioSelectorWhenUnmuted.Volume = AudioSelectorWhenMuted.Volume = x;
                })
                .AddTo(Anchors);
            
            // The notification UI always shows the selected device's settings (sounds, volume and
            // output device): reload on device switch and on config changes (the listenables replay,
            // so the initial state arrives too)
            Observable.Merge(
                    MicrophoneController.ObservableForProperty(x => x.DeviceId, skipInitial: true).ToUnit(),
                    configProvider.ListenTo(x => x.Notifications).ToUnit(),
                    configProvider.ListenTo(x => x.NotificationVolume).ToUnit(),
                    configProvider.ListenTo(x => x.DeviceNotifications).ToUnit(),
                    configProvider.ListenTo(x => x.OutputDeviceId).ToUnit())
                .ObserveOn(uiScheduler)
                .SubscribeSafe(_ => ReloadNotificationUi(), Log.HandleException)
                .AddTo(Anchors);

            // Edits to the selectors/volume/output device are persisted back to the selected device's
            // entry (or the global values for the "All devices"/empty selection)
            Observable.Merge(
                    AudioSelectorWhenMuted.ObservableForProperty(x => x.SelectedValue, skipInitial: true).ToUnit(),
                    AudioSelectorWhenUnmuted.ObservableForProperty(x => x.SelectedValue, skipInitial: true).ToUnit(),
                    WaveOutDeviceSelector.ObservableForProperty(x => x.SelectedItem, skipInitial: true).ToUnit(),
                    this.ObservableForProperty(x => x.AudioNotificationVolume, skipInitial: true).ToUnit())
                .Throttle(ConfigThrottlingTimeout)
                // On the UI scheduler like every other config pipeline: the save cascades
                // synchronously through the config provider's events, and a worker-thread save
                // racing the other pipelines interleaved its stale clone with newer writes
                .ObserveOn(uiScheduler)
                .SubscribeSafe(() => SaveDeviceNotifications(), Log.HandleUiException)
                .AddTo(Anchors);

            this.WhenAnyValue(x => x.WindowState)
                .SubscribeSafe(x => ShowInTaskbar = x != WindowState.Minimized, Log.HandleUiException)
                .AddTo(Anchors);
            
            viewController
                .WhenClosing
                .SubscribeSafe(x => HandleWindowClosing(viewController, x), Log.HandleUiException)
                .AddTo(Anchors);

            ToggleOverlayLockCommand = CommandWrapper.Create(ToggleOverlayCommandExecuted);
            ExitAppCommand = CommandWrapper.Create(ExitAppCommandExecuted);
            ShowAppCommand = CommandWrapper.Create(ShowAppCommandExecuted);
            OpenAppDataDirectoryCommand = CommandWrapper.Create(OpenAppDataDirectory);
            ResetOverlayPositionCommand = CommandWrapper.Create(ResetOverlayPositionCommandExecuted);
            RunAtLoginToggleCommand = CommandWrapper.Create<bool>(
                RunAtLoginCommandExecuted,
                startupManager != null ? startupManager.WhenAnyValue(x => x.IsReady) : Observable.Return(false));
            SelectMicrophoneIconCommand = CommandWrapper.Create(SelectMicrophoneIconCommandExecuted);
            SelectMutedMicrophoneIconCommand = CommandWrapper.Create(SelectMutedMicrophoneIconCommandExecuted);
            ResetMicrophoneIconsCommand = CommandWrapper.Create(ResetMicrophoneIconsCommandExecuted);
            AddSoundCommand = CommandWrapper.Create(AddSoundCommandExecuted);
            PlaySoundCommand = CommandWrapper.Create(PlaySoundCommandExecuted);

            configProvider.ListenTo(x => x.MinimizeOnClose)
                .ObserveOn(uiScheduler)
                .SubscribeSafe(x => MinimizeOnClose = x, Log.HandleException)
                .AddTo(Anchors);
            
            viewController
                .WhenLoaded
                .Take(1)
                .Select(_ => configProvider.ListenTo(y => y.StartMinimized))
                .Switch()
                .Take(1)
                .ObserveOn(uiScheduler)
                .SubscribeSafe(
                    x =>
                    {
                        if (x)
                        {
                            Log.Debug($"StartMinimized option is active - minimizing window, current state: {WindowState}");
                            StartMinimized = true;
                            viewController.Hide();
                        }
                        else
                        {
                            Log.Debug($"StartMinimized option is not active - showing window as Normal, current state: {WindowState}");
                            StartMinimized = false;
                            viewController.Show();
                        }
                    }, Log.HandleUiException)
                .AddTo(Anchors);

            // The output device selection is owned by the notification save pipeline (it is saved per
            // device), so this pipeline no longer mirrors it into the global config field
            Observable.Merge(
                    microphoneController.ObservableForProperty(x => x.MuteMode, skipInitial: true).ToUnit(),
                    this.ObservableForProperty(x => x.MinimizeOnClose, skipInitial: true).ToUnit(),
                    this.ObservableForProperty(x => x.Width, skipInitial: true).ToUnit(),
                    this.ObservableForProperty(x => x.Height, skipInitial: true).ToUnit(),
                    this.ObservableForProperty(x => x.Top, skipInitial: true).ToUnit(),
                    this.ObservableForProperty(x => x.Left, skipInitial: true).ToUnit(),
                    this.ObservableForProperty(x => x.StartMinimized, skipInitial: true).ToUnit())
                .Throttle(ConfigThrottlingTimeout)
                .ObserveOn(uiScheduler)
                .SubscribeSafe(() =>
                {
                    var config = configProvider.ActualConfig.CloneJson();
                    config.StartMinimized = StartMinimized;
                    config.MinimizeOnClose = MinimizeOnClose;
                    config.MainWindowBounds = new Rect(Left, Top, Width, Height);
                    if (JsonConvert.SerializeObject(config) == JsonConvert.SerializeObject(configProvider.ActualConfig))
                    {
                        // Config values were applied from the config file itself (e.g. window bounds round-trip) -
                        // nothing actually changed, skip the redundant write and any resulting feedback loop.
                        Log.Debug("Main configuration is unchanged, skipping save");
                        return;
                    }
                    configProvider.Save(config);
                }, Log.HandleUiException)
                .AddTo(Anchors);

            viewController.WhenLoaded
                .SubscribeSafe(() =>
                {
                    Log.Debug($"Main window loaded - loading overlay, current process({CurrentProcess.ProcessName} 0x{CurrentProcess.Id:x8}) main window: {CurrentProcess.MainWindowHandle} ({CurrentProcess.MainWindowTitle})");
                    overlayWindowController.RegisterChild(Overlay).AddTo(Anchors);
                    Log.Debug("Overlay loaded successfully");
                }, Log.HandleUiException)
                .AddTo(Anchors);

            configProvider.ListenTo(x => x.MainWindowBounds)
                .WithPrevious()
                .ObserveOn(uiScheduler)
                .SubscribeSafe(x =>
                {
                    Log.Debug($"Main window config bounds updated: {x}");

                    Rect bounds;
                    if (x.Current == null)
                    {
                        var monitorBounds = UnsafeNative.GetMonitorBounds(Rectangle.Empty).ScaleToWpf();
                        var monitorCenter = monitorBounds.Center();
                        bounds = new Rect(
                            monitorCenter.X - DefaultSize.Width / 2f,
                            monitorCenter.Y - DefaultSize.Height / 2f,
                            DefaultSize.Width,
                            DefaultSize.Height);
                    }
                    else
                    {
                        bounds = x.Current.Value;
                    }

                    Left = bounds.Left;
                    Top = bounds.Top;
                    Width = bounds.Width;
                    Height = bounds.Height;
                }, Log.HandleUiException)
                .AddTo(Anchors);
            
            var theme = Theme.Create(
                Theme.Light, 
                primary: SwatchHelper.Lookup[(MaterialDesignColor)PrimaryColor.BlueGrey], 
                accent: SwatchHelper.Lookup[(MaterialDesignColor) SecondaryColor.LightBlue]);
            var paletteHelper = new PaletteHelper();
            paletteHelper.SetTheme(theme);
            
            Binder.Attach(this).AddTo(Anchors);
        }

        /// <summary>
        ///     Renders the assembly version without a redundant trailing .0 revision (0.1.1.0 -> 0.1.1);
        ///     all four segments are kept when the revision is meaningful
        /// </summary>
        private static string FormatVersion(Version version)
        {
            return version.Revision == 0
                ? $"{version.Major}.{version.Minor}.{version.Build}"
                : version.ToString();
        }

        public bool IsElevated => appArguments.IsElevated;

        /// <summary>
        ///     True for debug builds (Debug configuration): the title-bar badge marks the run as a
        ///     development build. Debug builds run unelevated by design (asInvoker manifest), so
        ///     the badge tooltip also carries the "not all features may work" caveat the old
        ///     USER-MODE badge had. Note: appArguments.IsDebugMode is profile-based (-d / -p debug)
        ///     and says nothing about the build configuration, so the badge must not use it
        /// </summary>
        public bool IsDebugBuild
        {
            get
            {
#if DEBUG
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        ///     True when the application runs with a custom profile (-p &lt;name&gt;): autostart registration and
        ///     auto-updater are disabled, so the UI elements related to them must be greyed out
        /// </summary>
        public bool IsIsolatedMode => appArguments.IsIsolated();

        public ICommand ToggleOverlayLockCommand { get; }

        public ICommand ResetOverlayPositionCommand { get; }

        public ICommand ExitAppCommand { get; }

        public ICommand ShowAppCommand { get; }

        public ICommand SelectMutedMicrophoneIconCommand { get; }

        public ICommand SelectMicrophoneIconCommand { get; }

        public ICommand ResetMicrophoneIconsCommand { get; }

        public CommandWrapper OpenAppDataDirectoryCommand { get; }

        public CommandWrapper RunAtLoginToggleCommand { get; }

        public IMicSwitchOverlayViewModel Overlay { get; }

        public IAudioNotificationSelectorViewModel AudioSelectorWhenUnmuted { get; }

        public IAudioNotificationSelectorViewModel AudioSelectorWhenMuted { get; }

        public IMicrophoneControllerViewModel MicrophoneController { get; }

        public bool IsActive => mainWindowTracker.IsActive;

        public bool RunAtLogin => startupManager?.IsRegistered ?? false;

        public Size MinSize { get; } = new Size(600, 430);

        /// <summary>
        ///     The Y cap is the height at which the settings content fits exactly and the ScrollViewer's
        ///     vertical scrollbar disappears (measured at 96 DPI: 645 px; below that the content scrolls).
        ///     A taller cap only stretched the rows and left dead space above the bottom button row, so
        ///     vertical growth stops where the scrollbar disappears. Re-measure after layout changes by
        ///     resizing the window until the scrollbar goes away.
        /// </summary>
        public Size MaxSize { get; } = new Size(900, 645);

        // The default opens at the cap: the "everything fits, no scrollbar" size
        public Size DefaultSize { get; } = new Size(600, 645);

        private async Task PlaySoundCommandExecuted()
        {
            var notifications = new[] {AudioSelectorWhenMuted, AudioSelectorWhenUnmuted}
                .Where(x => !string.IsNullOrEmpty(x.SelectedValue))
                .ToArray();

            var notificationToPlay = notifications.Any() ? notifications.PickRandom().SelectedValue : AudioNotificationType.Bell.ToString();
            // The preview plays on the output device currently shown in the selector (the selected
            // microphone's effective device, or the global default for "All devices")
            await soundPlayer.Play(notificationToPlay, AudioNotificationVolume, WaveOutDeviceSelector.SelectedItem ?? WaveOutDevice.DefaultDevice);
        }

        /// <summary>
        ///     Loads the notification settings of the currently selected device into the UI: the
        ///     device's own entry, or the global defaults when it has none (or the selection is
        ///     empty / "All devices").
        /// </summary>
        private void ReloadNotificationUi()
        {
            reloadingNotifications = true;
            try
            {
                var deviceId = MicrophoneController.DeviceId;
                var config = configProvider.ActualConfig;
                var settings = DeviceNotificationPolicy.GetEffective(config, deviceId.LineId);
                var outputDeviceId = DeviceNotificationPolicy.GetOutputDeviceId(config, deviceId.LineId);
                Log.Debug($"Applying notification settings for '{deviceId}' (global defaults: {DeviceNotificationPolicy.IsGlobalTarget(deviceId.LineId)}): on={settings.On}, off={settings.Off}, volume={settings.Volume}, output={outputDeviceId}");
                AudioSelectorWhenUnmuted.SelectedValue = settings.On;
                AudioSelectorWhenMuted.SelectedValue = settings.Off;
                AudioNotificationVolume = settings.Volume;
                WaveOutDeviceSelector.SelectById(outputDeviceId);
            }
            finally
            {
                reloadingNotifications = false;
            }
        }

        /// <summary>
        ///     Persists the notification settings currently shown in the UI: the selected device's
        ///     own entry, or the global defaults when the selection is empty / "All devices". An
        ///     entry that merely duplicates the global defaults is pruned instead of stored.
        /// </summary>
        private void SaveDeviceNotifications()
        {
            if (reloadingNotifications)
            {
                // The UI was just reloaded from the config itself - nothing was changed by the user
                Log.Debug("Notification settings reload is in progress, skipping save");
                return;
            }

            var deviceId = MicrophoneController.DeviceId;
            var isGlobal = DeviceNotificationPolicy.IsGlobalTarget(deviceId.LineId);
            var on = AudioSelectorWhenUnmuted.SelectedValue;
            var off = AudioSelectorWhenMuted.SelectedValue;
            var volume = AudioNotificationVolume;
            // The selector never resolves to null in practice (it falls back to the default device);
            // if it ever does, keep the stored value instead of wiping it
            var outputDeviceId = WaveOutDeviceSelector.SelectedItem?.Id
                                   ?? DeviceNotificationPolicy.GetOutputDeviceId(configProvider.ActualConfig, deviceId.LineId);
            Log.Debug($"Saving notification settings for '{(isGlobal ? "global defaults" : deviceId.LineId)}': on={on}, off={off}, volume={volume}, output={outputDeviceId}");

            var config = configProvider.ActualConfig.CloneJson();
            if (isGlobal)
            {
                config.Notifications = new TwoStateNotification {On = on, Off = off};
                config.NotificationVolume = volume;
                config.OutputDeviceId = outputDeviceId;
            }
            else
            {
                // hand-edited configs may carry an explicit null (the startup repair normally
                // replaces it already): treat it as empty instead of crashing
                config.DeviceNotifications ??= new Dictionary<string, DeviceNotificationSettings>();
                var settings = new DeviceNotificationSettings {On = on, Off = off, Volume = volume, OutputDevice = outputDeviceId};
                if (DeviceNotificationPolicy.IsGlobalDefault(settings, config))
                {
                    config.DeviceNotifications.Remove(deviceId.LineId);
                }
                else
                {
                    config.DeviceNotifications[deviceId.LineId] = settings;
                }
            }

            if (JsonConvert.SerializeObject(config) == JsonConvert.SerializeObject(configProvider.ActualConfig))
            {
                // The values were applied from the config itself (e.g. a device switch reload) -
                // skip the redundant write and any resulting feedback loop
                Log.Debug("Notification settings are unchanged, skipping save");
                return;
            }

            configProvider.Save(config);
        }

        public WindowState WindowState { get; set; }

        public bool ShowOverlaySettings => Overlay.OverlayVisibilityMode != OverlayVisibilityMode.Never;

        public Visibility Visibility { get; set; }

        public bool StartMinimized { get; set; }

        public bool MinimizeOnClose { get; set; }

        public Visibility TrayIconVisibility { get; set; }

        public bool ShowInTaskbar { get; set; }

        public string Title { get; }

        public IWaveOutDeviceSelectorViewModel WaveOutDeviceSelector { get; }
        
        public IImageProvider ImageProvider { get; }
        
        public IErrorMonitorViewModel ErrorMonitor { get; }

        public CommandWrapper AddSoundCommand { get; }
        
        public CommandWrapper PlaySoundCommand { get; }
        
        public string LastOpenedDirectory { get; private set; }

        public double Width { get; set; }

        public double Height { get; set; }

        public double Left { get; set; }

        public double Top { get; set; }

        public float AudioNotificationVolume { get; set; }

        public IApplicationUpdaterViewModel ApplicationUpdater { get; }

        public bool IsDebugMode => appArguments.IsDebugMode;
        
        private Task ToggleOverlayCommandExecuted()
        {
            if (Overlay.IsLocked && Overlay.UnlockWindowCommand.CanExecute(null))
            {
                Overlay.UnlockWindowCommand.Execute(null);
            }
            else if (!Overlay.IsLocked && Overlay.LockWindowCommand.CanExecute(null))
            {
                Overlay.LockWindowCommand.Execute(null);
            }
            return Task.CompletedTask;
        }

        private Task ExitAppCommandExecuted()
        {
            Log.Debug("Closing application");
            configProvider.Save(configProvider.ActualConfig);
            Application.Current.Shutdown();
            return Task.CompletedTask;
        }

        private Task ShowAppCommandExecuted()
        {
            if (Visibility != Visibility.Visible)
            {
                Log.Debug($"Showing application, currents state: {Visibility}");
                viewController.Show();
            }
            else
            {
                Log.Debug($"Hiding application, currents state: {Visibility}");
                viewController.Hide();
            }
            return Task.CompletedTask;
        }

        private void HandleWindowClosing(IViewController viewController, CancelEventArgs args)
        {
            Log.Info($"Main window is closing(cancel: {args.Cancel}), {nameof(Visibility)}: {Visibility}, {nameof(MicSwitchConfig.MinimizeOnClose)}: {configProvider.ActualConfig.MinimizeOnClose}, {nameof(applicationAccessor.IsExiting)}: {applicationAccessor.IsExiting}");
            if (MinimizeOnClose && !applicationAccessor.IsExiting)
            {
                Log.Info("Cancelling main window closure (will be ignored during app shutdown)");
                args.Cancel = true;
                viewController.Hide();
            }
        }

        private async Task SelectMicrophoneIconCommandExecuted()
        {
            var icon = await SelectIcon();
            if (icon == null)
            {
                return;
            }

            var config = overlayConfigProvider.ActualConfig.CloneJson();
            config.MicrophoneIcon = icon;
            overlayConfigProvider.Save(config);
        }
        
        private async Task SelectMutedMicrophoneIconCommandExecuted()
        {
            var icon = await SelectIcon();
            if (icon == null)
            {
                return;
            }

            var config = overlayConfigProvider.ActualConfig.CloneJson();
            config.MutedMicrophoneIcon = icon;
            overlayConfigProvider.Save(config);
        }

        private Task ResetMicrophoneIconsCommandExecuted()
        {
            var config = overlayConfigProvider.ActualConfig.CloneJson();
            config.MicrophoneIcon = null;
            config.MutedMicrophoneIcon = null;
            overlayConfigProvider.Save(config);
            return Task.CompletedTask;
        }

        private Task RunAtLoginCommandExecuted(bool runAtLogin)
        {
            if (appArguments.IsIsolated())
            {
                Log.Warn("Autostart registration is disabled in isolated mode");
                return Task.CompletedTask;
            }

            if (startupManager == null)
            {
                Log.Warn("Startup manager is not initialized, autostart toggle is unavailable");
                return Task.CompletedTask;
            }

            if (runAtLogin)
            {
                if (!startupManager.Register())
                {
                    Log.Warn("Failed to add application to Auto-start");
                }
                else
                {
                    Log.Info($"Application successfully added to Auto-start");
                }
            }
            else
            {
                if (!startupManager.Unregister())
                {
                    Log.Warn("Failed to remove application from Auto-start");
                }
                else
                {
                    Log.Info("Application successfully removed from Auto-start");
                }
            }
            return Task.CompletedTask;
        }

        private Task ResetOverlayPositionCommandExecuted()
        {
            Log.Debug($"Resetting overlay position, current size: {Overlay.NativeBounds}");
            Overlay.ResetToDefault();
            return Task.CompletedTask;
        }

        private async Task OpenAppDataDirectory()
        {
            await Task.Run(() => Process.Start(ExplorerExecutablePath, appArguments.AppDataDirectory));
        }

        private Task AddSoundCommandExecuted()
        {
            Log.Info($"Showing OpenFileDialog to user");

            var op = new OpenFileDialog
            {
                Title = "Select a sound", 
                InitialDirectory = !string.IsNullOrEmpty(LastOpenedDirectory) && Directory.Exists(LastOpenedDirectory) 
                    ? LastOpenedDirectory
                    : Environment.GetFolderPath(Environment.SpecialFolder.CommonMusic),
                CheckPathExists = true,
                Multiselect = false,
                Filter = "All supported sound files|*.wav;*.mp3|All files|*.*"
            };

            if (op.ShowDialog() != true)
            {
                return Task.CompletedTask;
            }

            Log.Debug($"Adding notification {op.FileName}");
            LastOpenedDirectory = Path.GetDirectoryName(op.FileName);
            var notification = notificationsManager.AddFromFile(new FileInfo(op.FileName));
            Log.Debug($"Added notification {notification}, list of notifications: {notificationsManager.Notifications.JoinStrings(", ")}");
            return Task.CompletedTask;
        }

        private static async Task<byte[]> SelectIcon()
        {
            Log.Info($"Showing OpenFileDialog to user");

            var initialDirectory = string.Empty;
            var op = new OpenFileDialog
            {
                Title = "Select an icon", 
                InitialDirectory = !string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory) 
                    ? initialDirectory
                    : Environment.GetFolderPath(Environment.SpecialFolder.CommonPictures),
                CheckPathExists = true,
                Multiselect = false,
                Filter = "All supported graphics|*.jpg;*.jpeg;*.png;*.bmp;*.gif|All files|*.*"
            };

            if (op.ShowDialog() != true)
            {
                Log.Info("User cancelled OpenFileDialog");
                return null;
            }

            Log.Debug($"Opening image {op.FileName}");
            return await File.ReadAllBytesAsync(op.FileName);
        }
    }
}