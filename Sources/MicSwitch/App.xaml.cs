using System.Reflection;
using System.Runtime.Versioning;
using System.Windows;
using MicSwitch.MainWindow.Models;
using MicSwitch.MainWindow.ViewModels;
using MicSwitch.Modularity;
using MicSwitch.Prism;
using MicSwitch.Services;
using PoeShared.Audio.ViewModels;
using PoeShared.Logging;
using PoeShared.Squirrel.Prism;
using PoeShared.Squirrel.Updater;
using Unity.Resolution;

namespace MicSwitch
{
    /// <summary>
    ///     Interaction logic for App.xaml
    /// </summary>
    [SupportedOSPlatform("Windows10.0.20348.0")]
    public partial class App : ApplicationBase
    {
        private static Mutex singleInstanceMutex;

        /// <summary>
        ///     Single-instance gate. A static constructor runs before the ApplicationBase constructor
        ///     (and therefore before IApplicationAccessor eagerly opens the exclusive ".running&lt;profile&gt;"
        ///     lock file), so a second instance of the same profile exits cleanly instead of crashing
        ///     with an unhandled IOException. The acquisition policy itself lives in
        ///     <see cref="SingleInstanceGate"/> (testable without a WPF Application).
        /// </summary>
        static App()
        {
            var appArguments = new AppArguments();
            var mutexId = BuildMutexId();
            var log = typeof(App).PrepareLogger();
            var isRestart = SingleInstanceGate.IsRestartRequested(Environment.GetCommandLineArgs());
            log.Debug($"Acquiring single-instance mutex {mutexId} (profile: {appArguments.Profile}, restart: {isRestart})...");
            singleInstanceMutex = new Mutex(false, mutexId);
            try
            {
                if (!SingleInstanceGate.Acquire(singleInstanceMutex, isRestart, log))
                {
                    log.Error($"Application is already running (profile: {appArguments.Profile}), mutex: {mutexId}");
                    ShowAlreadyRunningWarning();
                    Environment.Exit(0);
                }

                log.Debug($"Single-instance mutex {mutexId} was acquired");
            }
            catch (AbandonedMutexException ex)
            {
                // The previous owner terminated without releasing the mutex - ownership is granted to us,
                // which is exactly what a single-instance check wants
                log.Debug($"Mutex {mutexId} was abandoned, ownership was acquired", ex);
            }
        }

        private static string BuildMutexId()
        {
            // A single fixed name: only one MicSwitch may run at a time, regardless of the profile or
            // the -d debug flag. Two concurrent instances would otherwise fight over the same global
            // hotkey, and Windows only lets one process own a hotkey.
            return "MicSwitch{567EBFFF-E391-4B38-AC85-469978EB37C4}";
        }

        private static void ShowAlreadyRunningWarning()
        {
            var assemblyName = Assembly.GetExecutingAssembly().GetName();
            // Public version convention: x.y.z, the same as the window title and the release tags.
            // The revision is only rendered when it is meaningful (0.1.2.0 -> 0.1.2)
            var versionText = PublicVersion.Format(assemblyName.Version);
            var title = $"{assemblyName.Name} v{versionText}";
            MessageBox.Show("Application is already running !", title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void InitializeContainer()
        {
            Container.AddNewExtensionIfNotExists<UpdaterRegistrations>();

            var appArguments = Container.Resolve<IAppArguments>();
            if (appArguments.IsIsolated())
            {
                Log.Debug($"Isolated mode is active (profile: {appArguments.Profile}) - replacing auto-updater with a disabled stub");
                Container.RegisterSingleton<IApplicationUpdaterViewModel, DisabledApplicationUpdaterViewModel>();
            }

            Container
                .RegisterSingleton<IMicSwitchOverlayViewModel, MicSwitchOverlayViewModel>()
                .RegisterSingleton<IDeviceHotkeyManager, DeviceHotkeyManager>()
                .RegisterSingleton<IMicrophoneControllerViewModel, MicrophoneControllerViewModel>()
                .RegisterSingleton<IMainWindowViewModel, MainWindowViewModel>()
                .RegisterSingleton<IImageProvider, ImageProvider>()
                .RegisterSingleton<IConfigProvider, ConfigProviderFromFile>();

            Container
                .RegisterType<IMMDeviceControllerEx, ComplexMMDeviceController>()
                .RegisterType<IHotkeyEditorViewModel, HotkeyEditorViewModel>()
                // Replaces the shared PoeEye selector: the notification output device list hides the
                // virtual-cable loopbacks named after capture devices, and the selection raises
                // PropertyChanged so the per-device settings pipeline can observe it
                .RegisterSingleton<IWaveOutDeviceSelectorViewModel, NotificationOutputDeviceSelectorViewModel>()
                .RegisterSingleton<INotificationSoundPlayer, NotificationSoundPlayer>();
        }

        private void InitializeUpdateSettings()
        {
            var updateSourceProvider = Container.Resolve<IUpdateSourceProvider>();
            Log.Debug($"Reconfiguring {nameof(UpdateSettingsConfig)}, current update source: {updateSourceProvider.UpdateSource}");
            updateSourceProvider.KnownSources = UpdateSettings.WellKnownUpdateSources;
            Log.Debug(() => $"Update source provider {updateSourceProvider}, active: {updateSourceProvider.UpdateSource}, known sources: {updateSourceProvider.KnownSources.DumpToString()}");
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                // Stop the per-device hotkey trackers and release the device controllers they own
                Container.Resolve<IDeviceHotkeyManager>()?.Dispose();
                Log.Debug("DeviceHotkeyManager was disposed");
            }
            catch (Exception ex)
            {
                Log.Debug("Failed to dispose DeviceHotkeyManager", ex);
            }

            try
            {
                singleInstanceMutex?.ReleaseMutex();
                Log.Debug("Single instance mutex was released");
            }
            catch (Exception ex)
            {
                Log.Debug("Failed to release single instance mutex", ex);
            }

            base.OnExit(e);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            InitializeContainer();

            using var sw = new BenchmarkTimer("MainWindow initialization routine", Log);
            Log.Info($"Application startup detected, PID: {Process.GetCurrentProcess().Id}");

            var appArguments = Container.Resolve<IAppArguments>();
            if (appArguments.IsIsolated())
            {
                Log.Warn($"Running in ISOLATED mode (profile: {appArguments.Profile}) - configuration, logs and system side effects are separated from the default installation");
            }

            Log.Debug("Resolving squirrel events handler");
            var squirrelEventsHandler = Container.Resolve<ISquirrelEventsHandler>();
            Log.Debug(() => $"Resolved squirrel events handler: {squirrelEventsHandler}");

            var configProvider = Container.Resolve<IConfigProvider>();
            if (configProvider is ConfigProviderFromFile fromFile)
            {
                Log.Debug("Loading initial configuration");
                var defaultConfigProviderStrategy = Container.Resolve<UseDefaultIfFailureConfigProviderStrategy>();
                fromFile.RegisterStrategy(defaultConfigProviderStrategy);
                fromFile.Reload();
            }

            Log.Debug("Initial configuration loaded");

            InitializeUpdateSettings();

            sw.Step("Actualizing configuration format");
            Log.Debug("Initializing config provider");
            var hotkeyConfigProvider = Container.Resolve<IConfigProvider<MicSwitchHotkeyConfig>>();
            var overlayConfigProvider = Container.Resolve<IConfigProvider<MicSwitchOverlayConfig>>();
            var mainConfigProvider = Container.Resolve<IConfigProvider<MicSwitchConfig>>();
            ActualizeConfig(mainConfigProvider, hotkeyConfigProvider);
            ActualizeConfig(mainConfigProvider, overlayConfigProvider);
            ActualizeConfig(mainConfigProvider);

            // Construct the per-device hotkey manager now that the config has been actualized:
            // it subscribes to the hotkey config (replayed, so the current bindings arrive
            // immediately) and builds one tracker per bound (device, slot) gesture pair
            sw.Step("Initializing per-device hotkey manager");
            Container.Resolve<IDeviceHotkeyManager>();
            Log.Debug("Per-device hotkey manager initialized");

            sw.Step("Registering overlay");
            var overlayController = Container.Resolve<IOverlayWindowController>(WellKnownWindows.AllWindows);
            var overlayViewModelFactory = Container.Resolve<IFactory<IMicSwitchOverlayViewModel, IOverlayWindowController>>();
            var overlayViewModel = overlayViewModelFactory.Create(overlayController).AddTo(Anchors);

            var mainWindow = Container.Resolve<MainWindow.Views.MainWindow>();
            Current.MainWindow = mainWindow;
            sw.Step($"Main window view initialized");

            var viewController = new WindowViewController(mainWindow);
            var mainWindowViewModel = Container.Resolve<IMainWindowViewModel>(
                new DependencyOverride<IWindowViewController>(viewController),
                new DependencyOverride<IOverlayWindowController>(overlayController)).AddTo(Anchors);
            sw.Step($"Main window view model resolved");
            mainWindow.DataContext = mainWindowViewModel;
            sw.Step($"Main window view model assigned");
            mainWindow.Show();
            sw.Step($"Main window shown");
        }

        private void ActualizeConfig(IConfigProvider<MicSwitchConfig> mainConfigProvider)
        {
            ConfigMigrations.ActualizeMainConfig(Log, mainConfigProvider);
            ConfigMigrations.ActualizeDeviceNotificationsConfig(Log, mainConfigProvider);
        }

        private void ActualizeConfig(IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchHotkeyConfig> hotkeyConfigProvider)
        {
            ConfigMigrations.ActualizeHotkeyConfig(Log, mainConfigProvider, hotkeyConfigProvider);
            ConfigMigrations.ActualizePerDeviceHotkeyConfig(Log, mainConfigProvider, hotkeyConfigProvider);
        }

        private void ActualizeConfig(IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchOverlayConfig> overlayConfigProvider)
        {
            ConfigMigrations.ActualizeOverlayConfig(Log, mainConfigProvider, overlayConfigProvider);
        }
    }
}