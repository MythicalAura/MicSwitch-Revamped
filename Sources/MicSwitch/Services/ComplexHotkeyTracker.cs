using System.Drawing;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using PInvoke;

namespace MicSwitch.Services
{
    internal sealed class ComplexHotkeyTracker : DisposableReactiveObject, IComplexHotkeyTracker
    {
        private static readonly IFluentLog Log = typeof(ComplexHotkeyTracker).PrepareLogger();
        private static readonly Process CurrentProcess = Process.GetCurrentProcess();

        private readonly IHotkeyConverter hotkeyConverter;
        private readonly IConfigProvider<MicSwitchHotkeyConfig> configProvider;
        private readonly IHotkeyTracker hotkeyTracker;
        private readonly object hookFormGate = new();
        private HookForm hookForm;
        private bool shutdownRequested; // guarded by hookFormGate

        public ComplexHotkeyTracker(
            [NotNull] IHotkeyConverter hotkeyConverter,
            [NotNull] IConfigProvider<MicSwitchHotkeyConfig> configProvider,
            [NotNull] IFactory<IHotkeyTracker> hotkeyTrackerFactory)
        {
            this.hotkeyConverter = hotkeyConverter;
            this.configProvider = configProvider;
            this.hotkeyTracker = hotkeyTrackerFactory.Create();
            Log.Debug($"Scheduling HotkeyTracker initialization using background scheduler");
            this.RaiseWhenSourceValue(x => x.IsActive, hotkeyTracker, x => x.IsActive).AddTo(Anchors);
            
            var bgThread = new Thread(x => Initialize())
            {
                IsBackground = true, 
                ApartmentState = ApartmentState.STA, 
                Name = "HotkeyTracker"
            };
            bgThread.Start();
        }

        public bool IsActive => hotkeyTracker.IsActive;

        public override void Dispose()
        {
            Log.Debug("Disposing ComplexHotkeyTracker");
            lock (hookFormGate)
            {
                shutdownRequested = true;
                var form = hookForm;
                hookForm = null;
                // Close the hidden message-loop window on its own thread so ShowDialog returns
                // and the background thread exits gracefully instead of being killed at process exit
                form?.RequestClose();
            }

            base.Dispose(); // disposes Anchors: config WhenChanged subscription + IsActive relay
            hotkeyTracker.Dispose(); // stops the hotkey/input pipeline
            Log.Debug("ComplexHotkeyTracker disposed");
        }

        private void Initialize()
        {
            Log.Debug($"Initializing HotkeyTracker");

            var configSubscription = configProvider.WhenChanged
                .Select(x => new { Hotkey = x.Hotkey ?? HotkeyConfig.Empty, x.MuteMode, x.Hotkey?.IgnoreModifiers })
                .SubscribeSafe(
                    config =>
                    {
                        hotkeyTracker.IgnoreModifiers = config.IgnoreModifiers ?? false;
                        
                        hotkeyTracker.Clear();
                        try
                        {
                            hotkeyTracker.Add(hotkeyConverter.ConvertFromString(config.Hotkey.Key));
                            hotkeyTracker.Add(hotkeyConverter.ConvertFromString(config.Hotkey.AlternativeKey));
                        }
                        catch (Exception e)
                        {
                            Log.Error($"Failed to parse config hotkeys: {config.Hotkey}", e);
                        }

                        hotkeyTracker.HotkeyMode = config.MuteMode == MuteMode.PushToMute || config.MuteMode == MuteMode.PushToTalk
                            ? HotkeyMode.Hold
                            : HotkeyMode.Click;
                        hotkeyTracker.SuppressKey = config.Hotkey.Suppress;
                    }, Log.HandleUiException);

            HookForm form;
            lock (hookFormGate)
            {
                if (shutdownRequested)
                {
                    Log.Debug("Shutdown already requested - skipping HotkeyTracker initialization");
                    configSubscription.Dispose();
                    return;
                }

                configSubscription.AddTo(Anchors);
                Log.Debug($"Creating form for hooking keyboard and mouse events, process main window: {CurrentProcess.MainWindowTitle} {CurrentProcess.MainWindowHandle}");
                form = hookForm = new HookForm();
            }

            try
            {
                Log.Debug($"Running message loop in hook form");
                var result = form.ShowDialog();
                Log.Debug($"Message loop terminated gracefully, dialog result: {result}");
            }
            catch (Exception e)
            {
                Log.HandleUiException(new ApplicationException("Exception occurred in Complex Hotkey message loop", e));
            }
            finally
            {
                Log.Debug($"Hook form thread terminated");
            }
        }

        private sealed class HookForm : Window
        {
            private readonly CompositeDisposable anchors = new CompositeDisposable();
            private int closeRequested; // 0/1 via Interlocked
            private const int HWND_MESSAGE = -3;

            public HookForm()
            {
                var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
                Title = $"{assembly.GetName().Name} {assembly.GetName().Version} {nameof(HookForm)}";
                ShowInTaskbar = false;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                Width = 0;
                Height = 0;
                this.Loaded += OnLoaded;
                Log.Info("HookForm created");

                this.LogWndProc("HookForm").AddTo(anchors);
            }

            /// <summary>
            /// Posts a close request to this window's dispatcher. Safe to call from any thread and
            /// idempotent: repeated calls (or calls after the window is already closed) are ignored.
            /// </summary>
            public void RequestClose()
            {
                if (Interlocked.Exchange(ref closeRequested, 1) != 0)
                {
                    return;
                }

                try
                {
                    Dispatcher.BeginInvoke(new Action(Close), DispatcherPriority.Background);
                }
                catch (Exception e) // the owning thread has already exited - nothing left to close
                {
                    Log.Debug("HookForm close request failed (dispatcher unavailable)", e);
                }
            }

            private void OnLoaded(object sender, RoutedEventArgs e)
            {
                this.Loaded -= OnLoaded;

                Log.Info("HookForm loaded, applying style...");
                var hwnd = new WindowInteropHelper(this).EnsureHandle();
                Log.Debug($"HookForm handle: {hwnd.ToHexadecimal()}");
                UnsafeNative.HideSystemMenu(hwnd);
                UnsafeNative.SetWindowExTransparent(hwnd);
                UnsafeNative.SetWindowRgn(hwnd, Rectangle.Empty);
                Log.Info("HookForm successfully initialized");
            }

            protected override void OnClosed(EventArgs e)
            {
                Interlocked.Exchange(ref closeRequested, 1);
                base.OnClosed(e);
                anchors.Dispose();
            }
            
            protected override void OnSourceInitialized(EventArgs e)
            {
                base.OnSourceInitialized(e);
                if (PresentationSource.FromVisual(this) is HwndSource hwndSource)
                {
                    User32.SetParent(hwndSource.Handle, (IntPtr)HWND_MESSAGE);
                }
            }
        }
    }
}