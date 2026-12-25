using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using System.Reactive.Disposables;
using System.Threading.Tasks;
using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using PoeShared.Audio.Models;
using PoeShared.Audio.Services;
using PoeShared.Modularity;
using PoeShared.Prism;
using PoeShared.Scaffolding;
using PoeShared.UI;

namespace MicSwitch.Services
{
    /// <summary>
    ///     Implements the per-device hotkey bindings: for every bound (device, slot) pair with at least
    ///     one gesture, a dedicated <see cref="IHotkeyTracker"/> is created (trackers are cheap - they all
    ///     share the single global keyboard event source), and its presses act only on the device(s) the
    ///     binding names. The "All devices" binding fans out to every connected device.
    ///
    ///     Slot semantics mirror the former single-device hotkey handling in
    ///     <see cref="MicSwitch.MainWindow.ViewModels.MicrophoneControllerViewModel"/>:
    ///     the primary slot follows the global mute mode (toggle / push-to-talk / push-to-mute),
    ///     while the additional slots are explicit actions (toggle / mute / unmute / PTT / PTM).
    ///
    ///     The manager also owns notification playback for every registered device: a mute change on
    ///     any connected device plays that device's own notification sound, volume and output device
    ///     (resolved via <see cref="DeviceNotificationPolicy"/>), regardless of which device is
    ///     selected in the settings UI.
    /// </summary>
    internal sealed class DeviceHotkeyManager : DisposableReactiveObjectWithLogger, IDeviceHotkeyManager
    {
        private readonly IConfigProvider<MicSwitchHotkeyConfig> configProvider;
        private readonly IConfigProvider<MicSwitchConfig> mainConfigProvider;
        private readonly IAudioNotificationsManager notificationsManager;
        private readonly IAudioPlayer audioPlayer;
        private readonly IMMDeviceProvider deviceProvider;
        private readonly IFactory<MultimediaDeviceController, IMMDeviceProvider> controllerFactory;
        private readonly IFactory<IHotkeyTracker> trackerFactory;
        private readonly IHotkeyConverter hotkeyConverter;
        private readonly IScheduler uiScheduler;

        // UI-thread only: mirrors the connected capture devices so a binding can target a device
        // that is not the one currently selected in the settings UI
        private readonly Dictionary<string, DeviceRegistration> registrations = new();

        private CompositeDisposable trackers = new();

        public DeviceHotkeyManager(
            IConfigProvider<MicSwitchHotkeyConfig> configProvider,
            IConfigProvider<MicSwitchConfig> mainConfigProvider,
            IAudioNotificationsManager notificationsManager,
            IAudioPlayer audioPlayer,
            IMMCaptureDeviceProvider deviceProvider,
            IFactory<MultimediaDeviceController, IMMDeviceProvider> controllerFactory,
            IFactory<IHotkeyTracker> trackerFactory,
            IHotkeyConverter hotkeyConverter,
            [Dependency(WellKnownSchedulers.UI)] IScheduler uiScheduler)
        {
            this.configProvider = configProvider;
            this.mainConfigProvider = mainConfigProvider;
            this.notificationsManager = notificationsManager;
            this.audioPlayer = audioPlayer;
            this.deviceProvider = deviceProvider;
            this.controllerFactory = controllerFactory;
            this.trackerFactory = trackerFactory;
            this.hotkeyConverter = hotkeyConverter;
            this.uiScheduler = uiScheduler;

            deviceProvider.Devices
                .ToObservableChangeSet()
                .ObserveOn(uiScheduler)
                .OnItemAdded(RegisterController)
                .OnItemRemoved(UnregisterController)
                .SubscribeToErrors(Log.HandleUiException)
                .AddTo(Anchors);

            configProvider.WhenChanged
                .ObserveOn(uiScheduler)
                .SubscribeSafe(_ => RebuildTrackers(), Log.HandleUiException)
                .AddTo(Anchors);
        }

        public override void Dispose()
        {
            Log.Debug("Disposing DeviceHotkeyManager");

            // Stop reacting to hotkeys and mute changes first, then release the device controllers we own
            trackers.Dispose();
            foreach (var registration in registrations.Values)
            {
                registration.Subscriptions.Dispose();
                registration.Controller.Dispose();
            }

            registrations.Clear();
            base.Dispose();
            Log.Debug("DeviceHotkeyManager disposed");
        }

        private void RegisterController(MMDeviceId deviceId)
        {
            // The "All devices" pseudo-device is not a real line: its bindings are resolved by fan-out
            // (see ResolveTargets), so no controller is created for it
            if (deviceId.IsEmpty || deviceId.LineId == MMDeviceId.All.LineId || registrations.ContainsKey(deviceId.LineId))
            {
                return;
            }

            var controller = controllerFactory.Create(deviceProvider);
            controller.DeviceId = deviceId;
            var registration = new DeviceRegistration(controller);
            registrations[deviceId.LineId] = registration;

            // Notification playback: a mute change on this device plays that device's own sound, no
            // matter which device is selected in the settings UI. Binding the controller makes it
            // re-raise its current mute state once (~50 ms later, the state sync), so the first
            // emission pair is collapsed by DistinctUntilChanged and the baseline dropped by Skip(1) -
            // only real mute changes are played, never the registration itself.
            controller
                .WhenAnyValue(x => x.Mute)
                .Where(x => x.HasValue)
                .Select(x => x.Value)
                .DistinctUntilChanged()
                .Skip(1)
                .ObserveOn(uiScheduler)
                .SubscribeSafe(isMuted => PlayDeviceNotification(deviceId.LineId, isMuted), Log.HandleUiException)
                .AddTo(registration.Subscriptions);

            Log.Debug(() => $"Per-device hotkey registry: controller registered for {deviceId}");
        }

        private void UnregisterController(MMDeviceId deviceId)
        {
            if (registrations.Remove(deviceId.LineId, out var registration))
            {
                registration.Subscriptions.Dispose();
                registration.Controller.Dispose();
                Log.Debug(() => $"Per-device hotkey registry: controller unregistered for {deviceId}");
            }
        }

        private void RebuildTrackers()
        {
            var previous = trackers;
            trackers = new CompositeDisposable();
            previous.Dispose();

            var config = configProvider.ActualConfig;
            var bindings = config.DeviceHotkeys ?? new Dictionary<string, DeviceHotkeyBindings>();

            Log.Debug(() => $"Rebuilding per-device hotkey trackers: {bindings.Count} device binding(s)");
            foreach (var binding in bindings)
            {
                var lineId = binding.Key;
                var slots = binding.Value ?? new DeviceHotkeyBindings();

                // The primary slot follows the device's own mute mode (toggle / push-to-talk / push-to-mute)
                var primaryMode = DeviceModePolicy.GetMuteMode(config, lineId) is MuteMode.PushToTalk or MuteMode.PushToMute
                    ? HotkeyMode.Hold
                    : HotkeyMode.Click;

                // The primary slot always tracks the gesture; the former single-device code only
                // processed it while the app window was in the background (HandleApplicationKeys=false)
                AddTracker(lineId, slots.Hotkey, primaryMode, handleApplicationKeys: false, isActive => ApplyPrimary(lineId, isActive));

                // Additional slots mirror the former PrepareTracker behavior: active only while the
                // "Additional hotkeys" section is enabled, and processed even when the app is active
                if (config.EnableAdvancedHotkeys)
                {
                    AddTracker(lineId, slots.HotkeyForToggle, HotkeyMode.Click, handleApplicationKeys: true, _ => ApplyToggle(lineId));
                    AddTracker(lineId, slots.HotkeyForMute, HotkeyMode.Hold, handleApplicationKeys: true, isActive => ApplyLevel(lineId, isActive, true));
                    AddTracker(lineId, slots.HotkeyForUnmute, HotkeyMode.Hold, handleApplicationKeys: true, isActive => ApplyLevel(lineId, isActive, false));
                    AddTracker(lineId, slots.HotkeyForPushToTalk, HotkeyMode.Hold, handleApplicationKeys: true, isActive => ApplyPushToTalk(lineId, isActive));
                    AddTracker(lineId, slots.HotkeyForPushToMute, HotkeyMode.Hold, handleApplicationKeys: true, isActive => ApplyPushToMute(lineId, isActive));
                }
            }
        }

        private void AddTracker(string lineId, HotkeyConfig hotkey, HotkeyMode mode, bool handleApplicationKeys, Action<bool> apply)
        {
            var gestures = new List<HotkeyGesture>();
            try
            {
                // "None" (and empty strings) convert to an empty gesture - an unassigned slot, not a bind
                if (!string.IsNullOrWhiteSpace(hotkey?.Key))
                {
                    var gesture = hotkeyConverter.ConvertFromString(hotkey.Key);
                    if (!gesture.IsEmpty)
                    {
                        gestures.Add(gesture);
                    }
                }

                if (!string.IsNullOrWhiteSpace(hotkey?.AlternativeKey))
                {
                    var gesture = hotkeyConverter.ConvertFromString(hotkey.AlternativeKey);
                    if (!gesture.IsEmpty)
                    {
                        gestures.Add(gesture);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error($"Failed to parse per-device hotkey config for '{lineId}': {hotkey?.Dump()}", e);
                return;
            }

            if (gestures.Count == 0)
            {
                return;
            }

            var tracker = trackerFactory.Create();
            tracker.HotkeyMode = mode;
            tracker.SuppressKey = hotkey.Suppress;
            tracker.IgnoreModifiers = hotkey.IgnoreModifiers;
            tracker.HandleApplicationKeys = handleApplicationKeys;
            tracker.Add(gestures.ToArray());

            tracker
                .WhenAnyValue(x => x.IsActive)
                .Skip(1)
                .ObserveOn(uiScheduler)
                .SubscribeSafe(isActive => apply(isActive), Log.HandleUiException)
                .AddTo(trackers);

            trackers.Add(tracker);
            Log.Debug(() => $"Registered per-device hotkey [{string.Join(", ", gestures)}] for '{lineId}' ({mode})");
        }

        private void ApplyPrimary(string lineId, bool isActive)
        {
            var muteMode = DeviceModePolicy.GetMuteMode(configProvider.ActualConfig, lineId);
            foreach (var controller in ResolveTargets(lineId))
            {
                var mute = MuteModePolicy.GetHotkeyMute(muteMode, isActive, controller.Mute);
                Log.Debug(() => $"Per-device primary hotkey for '{lineId}' (mode: {muteMode}) is setting Mute={mute}");
                controller.Mute = mute;
            }
        }

        private void ApplyToggle(string lineId)
        {
            foreach (var controller in ResolveTargets(lineId))
            {
                Log.Debug(() => $"Per-device toggle hotkey for '{lineId}' is flipping Mute");
                controller.Mute = !controller.Mute;
            }
        }

        private void ApplyLevel(string lineId, bool isActive, bool mute)
        {
            if (!isActive)
            {
                return;
            }

            foreach (var controller in ResolveTargets(lineId))
            {
                Log.Debug(() => $"Per-device hotkey for '{lineId}' is setting Mute={mute}");
                controller.Mute = mute;
            }
        }

        private void ApplyPushToTalk(string lineId, bool isActive)
        {
            foreach (var controller in ResolveTargets(lineId))
            {
                Log.Debug(() => $"Per-device push-to-talk hotkey for '{lineId}' is setting Mute={!isActive}");
                controller.Mute = !isActive;
            }
        }

        private void ApplyPushToMute(string lineId, bool isActive)
        {
            foreach (var controller in ResolveTargets(lineId))
            {
                Log.Debug(() => $"Per-device push-to-mute hotkey for '{lineId}' is setting Mute={isActive}");
                controller.Mute = isActive;
            }
        }

        private IEnumerable<IMMDeviceController> ResolveTargets(string lineId)
        {
            if (string.Equals(lineId, MMDeviceId.All.LineId, StringComparison.Ordinal))
            {
                return registrations.Values
                    .Where(x => x.Controller.IsConnected)
                    .Select(x => (IMMDeviceController) x.Controller)
                    .ToList();
            }

            return registrations.TryGetValue(lineId, out var registration) && registration.Controller.IsConnected
                ? new[] { (IMMDeviceController) registration.Controller }
                : Enumerable.Empty<IMMDeviceController>();
        }

        private void PlayDeviceNotification(string lineId, bool isMuted)
        {
            var config = mainConfigProvider.ActualConfig;
            var settings = DeviceNotificationPolicy.GetEffective(config, lineId);
            var name = isMuted ? settings.Off : settings.On;
            if (string.IsNullOrEmpty(name))
            {
                Log.Debug(() => $"No notification sound configured for '{lineId}' ({(isMuted ? "muted" : "un-muted")} state), skipping playback");
                return;
            }

            var volume = settings.Volume;
            var outputDeviceId = DeviceNotificationPolicy.GetOutputDeviceId(config, lineId);
            Log.Debug(() => $"Playing notification '{name}' for '{lineId}' (muted: {isMuted}, volume: {volume}, output: {outputDeviceId})");
            // fire-and-forget: each notification plays to completion on its own, so sounds of
            // different devices can overlap instead of cancelling each other
            _ = PlayNotificationAsync(name, volume, lineId, isMuted, outputDeviceId);
        }

        private async Task PlayNotificationAsync(string name, float volume, string lineId, bool isMuted, string outputDeviceId)
        {
            try
            {
                // The playback device is resolved per notification: the interface only exposes the
                // manager-wide OutputDevice, and playback requests are raised serialized on the UI
                // scheduler, so setting it right before the call is race-free
                notificationsManager.OutputDevice = ResolveOutputDevice(outputDeviceId, lineId);
                await notificationsManager.PlayNotification(name, volume);
                Log.Debug($"Played notification '{name}' for '{lineId}' (muted: {isMuted})");
            }
            catch (Exception ex)
            {
                Log.Debug($"Failed to play notification '{name}' for '{lineId}'", ex);
            }
        }

        private WaveOutDevice ResolveOutputDevice(string outputDeviceId, string lineId)
        {
            if (string.IsNullOrWhiteSpace(outputDeviceId))
            {
                return WaveOutDevice.DefaultDevice;
            }

            try
            {
                // Enumerated on demand (playback is rare): the saved id may reference a device that is
                // no longer connected, or one hidden from the selector list
                var device = audioPlayer.GetDevices().FirstOrDefault(x => x.Id == outputDeviceId);
                if (device == null)
                {
                    Log.Debug(() => $"Output device '{outputDeviceId}' configured for '{lineId}' is not available, falling back to the default device");
                }

                return device ?? WaveOutDevice.DefaultDevice;
            }
            catch (Exception ex)
            {
                Log.Warn($"Failed to enumerate output devices for '{lineId}'", ex);
                return WaveOutDevice.DefaultDevice;
            }
        }

        /// <summary>
        ///     A registered device: its controller plus the lifetime-scoped subscriptions
        ///     (notification playback) that must be released together with it
        /// </summary>
        private sealed class DeviceRegistration
        {
            public MultimediaDeviceController Controller { get; }

            public CompositeDisposable Subscriptions { get; } = new();

            public DeviceRegistration(MultimediaDeviceController controller)
            {
                Controller = controller;
            }
        }
    }
}
