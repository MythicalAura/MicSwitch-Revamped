using System.Reflection;
using System.Runtime.Versioning;
using System.Windows;
using MicSwitch.MainWindow.Models;
using MicSwitch.MainWindow.ViewModels;
using MicSwitch.Modularity;
using MicSwitch.Prism;
using MicSwitch.Services;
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
        ///     with an unhandled IOException.
        /// </summary>
        static App()
        {
            var appArguments = new AppArguments();
            var mutexId = BuildMutexId();
            var log = typeof(App).PrepareLogger();
            log.Debug($"Acquiring single-instance mutex {mutexId} (profile: {appArguments.Profile})...");
            singleInstanceMutex = new Mutex(false, mutexId);
            try
            {
                if (!singleInstanceMutex.WaitOne(TimeSpan.Zero))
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
            var title = $"{assemblyName.Name} v{assemblyName.Version}";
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
                .RegisterSingleton<IOutputControllerViewModel, OutputControllerViewModel>()
                .RegisterSingleton<IMicSwitchOverlayViewModel, MicSwitchOverlayViewModel>()
                .RegisterSingleton<IComplexHotkeyTracker, ComplexHotkeyTracker>()
                .RegisterSingleton<IMicrophoneControllerViewModel, MicrophoneControllerViewModel>()
                .RegisterSingleton<IMainWindowViewModel, MainWindowViewModel>()
                .RegisterSingleton<IImageProvider, ImageProvider>()
                .RegisterSingleton<IConfigProvider, ConfigProviderFromFile>();

            Container
                .RegisterType<IMMDeviceControllerEx, ComplexMMDeviceController>()
                .RegisterType<IHotkeyEditorViewModel, HotkeyEditorViewModel>();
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
            Log.Debug($"Actualizing configuration format of {mainConfigProvider}");
            var config = mainConfigProvider.ActualConfig.CloneJson();
            if (config.Notification != null)
            {
                config.Notifications = new TwoStateNotification
                {
                    // initial configuration contained reversed values
                    Off = config.Notification.Value.On,
                    On = config.Notification.Value.Off
                };
                config.Notification = null;
                mainConfigProvider.Save(config);
                Log.Debug("Config format updated successfully");
            }
            else
            {
                // Do not rewrite the config file on every startup when there is nothing to migrate
                Log.Debug("Main configuration is up-to-date");
            }
        }

        private void ActualizeConfig(IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchHotkeyConfig> hotkeyConfigProvider)
        {
            Log.Debug($"Actualizing configuration format of {hotkeyConfigProvider}");

            var mainConfig = mainConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.SuppressHotkey == null)
            {
                Log.Debug("Main configuration is up-to-date");
                return;
            }

            Log.Warn($"Main configuration is obsolete, converting to a newer format: {new {mainConfig.MicrophoneHotkey, mainConfig.MicrophoneHotkeyAlt, mainConfig.SuppressHotkey}}");
            var config = hotkeyConfigProvider.ActualConfig.CloneJson();
            config.Hotkey = new HotkeyConfig()
            {
                Key = mainConfig.MicrophoneHotkey,
                AlternativeKey = mainConfig.MicrophoneHotkeyAlt,
                Suppress = mainConfig.SuppressHotkey ?? true
            };
            if (mainConfig.MuteMode != null)
            {
                config.MuteMode = mainConfig.MuteMode.Value;
            }

            hotkeyConfigProvider.Save(config);

            mainConfig.MicrophoneHotkey = null;
            mainConfig.MicrophoneHotkeyAlt = null;
            mainConfig.SuppressHotkey = null;
            mainConfig.MuteMode = null;
            mainConfigProvider.Save(mainConfig);
            Log.Debug("Config format updated successfully");
        }

        private void ActualizeConfig(IConfigProvider<MicSwitchConfig> mainConfigProvider, IConfigProvider<MicSwitchOverlayConfig> overlayConfigProvider)
        {
            Log.Debug($"Actualizing configuration format of {overlayConfigProvider}");

            var mainConfig = mainConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.OverlayBounds == null)
            {
                Log.Debug("Main configuration is up-to-date");
                return;
            }

            Log.Warn($"Main configuration is obsolete, converting to a newer format: {new {mainConfig.OverlayBounds, mainConfig.OverlayEnabled}}");
            var config = overlayConfigProvider.ActualConfig.CloneJson();
            if (mainConfig.OverlayBounds != null)
            {
                config.OverlayBounds = mainConfig.OverlayBounds.Value;
            }

            if (mainConfig.OverlayEnabled != null)
            {
                config.OverlayVisibilityMode = mainConfig.OverlayEnabled == false ? OverlayVisibilityMode.Never : OverlayVisibilityMode.Always;
            }

            if (mainConfig.OverlayOpacity != null)
            {
                config.OverlayOpacity = mainConfig.OverlayOpacity.Value;
            }

            if (mainConfig.MicrophoneIcon != null)
            {
                config.MicrophoneIcon = mainConfig.MicrophoneIcon;
            }

            if (mainConfig.MutedMicrophoneIcon != null)
            {
                config.MutedMicrophoneIcon = mainConfig.MutedMicrophoneIcon;
            }

            overlayConfigProvider.Save(config);

            mainConfig.OverlayBounds = null;
            mainConfig.OverlayEnabled = null;
            mainConfig.OverlayOpacity = null;
            mainConfig.OverlayLocation = null;
            mainConfig.OverlaySize = null;
            mainConfig.MicrophoneIcon = null;
            mainConfig.MutedMicrophoneIcon = null;
            mainConfigProvider.Save(mainConfig);
            Log.Debug("Config format updated successfully");
        }
    }
}