using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using AutoCompleteTextBox.Editors;
using DynamicData;
using MicSwitch.Modularity;
using NAudio.CoreAudioApi;
using NAudio.Utils;
using PoeShared.Audio.Models;
using PoeShared.Audio.Services;
using PoeShared.Audio.ViewModels;
using PoeShared.Logging;
using PoeShared.Prism;
using PoeShared.Scaffolding;
using Unity;

namespace MicSwitch.MainWindow.ViewModels
{
    /// <summary>
    ///     The notification output device selector: lists the playback endpoints the notification
    ///     sounds can play on, hiding the virtual-cable loopbacks named after capture devices (see
    ///     <see cref="NotificationOutputDeviceFilter"/>), and raising PropertyChanged for the
    ///     selection (the shared PoeEye selector does not), so the settings UI can show the selected
    ///     microphone's effective output device and the save pipeline can observe user changes.
    /// </summary>
    internal sealed class NotificationOutputDeviceSelectorViewModel : DisposableReactiveObject, IWaveOutDeviceSelectorViewModel
    {
        private static readonly IFluentLog Log = typeof(NotificationOutputDeviceSelectorViewModel).PrepareLogger();

        // Distinct from ConfigPersistence.ThrottlingTimeout (config saves): this debounces the
        // device-list refresh (the retry timer plus device add/remove/state-change events), so it
        // is deliberately shorter - the list should react to a plug/unplug quickly
        private static readonly TimeSpan DeviceListRefreshThrottlingTimeout = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan RetryTimeout = TimeSpan.FromSeconds(60);

        private readonly IAudioPlayer audioPlayer;
        private readonly ISourceCache<WaveOutDevice, string> devicesSource = new SourceCache<WaveOutDevice, string>(x => x.Id);
        private readonly MultimediaNotificationClient notificationClient = new();
        private readonly MMDeviceEnumerator deviceEnumerator;

        private WaveOutDevice selectedItem;

        public NotificationOutputDeviceSelectorViewModel(
            IAudioPlayer audioPlayer,
            [Dependency(WellKnownSchedulers.UI)] IScheduler uiScheduler)
        {
            this.audioPlayer = audioPlayer;
            devicesSource
                .Connect()
                .OnItemAdded(x => Log.Debug(() => $"Added WaveOut device: {x.Name}"))
                .OnItemRemoved(x => Log.Debug(() => $"Removed WaveOut device: {x.Name}"))
                .ObserveOn(uiScheduler)
                .BindToCollection(out var devices)
                .SubscribeToErrors(Log.HandleException)
                .AddTo(Anchors);
            Devices = devices;

            // The timer fires immediately (initial list) and then every minute; device change
            // events trigger a refresh right away
            Observable.Merge(
                    Observables.BlockingTimer(RetryTimeout).ToUnit(),
                    notificationClient.WhenDeviceAdded.Do(deviceId => Log.Debug(() => $"[Notification] Device added, id: {deviceId}")).ToUnit(),
                    notificationClient.WhenDeviceStateChanged.Do(x => Log.Debug(() => $"[Notification] Device state changed, id: {x.deviceId}, state: {x.newState}")).ToUnit(),
                    notificationClient.WhenDeviceRemoved.Do(deviceId => Log.Debug(() => $"[Notification] Device removed, id: {deviceId}")).ToUnit())
                .Throttle(DeviceListRefreshThrottlingTimeout)
                .RetryWithDelay(RetryTimeout)
                .SubscribeSafe(HandleDevicesUpdate, Log.HandleException)
                .AddTo(Anchors);

            deviceEnumerator = new MMDeviceEnumerator().AddTo(Anchors);
            Observable
                .Start(() =>
                {
                    Log.Debug(() => $"Registering NotificationCallback using {deviceEnumerator}");
                    var hResult = deviceEnumerator.RegisterEndpointNotificationCallback(notificationClient);
                    if (hResult != HResult.S_OK)
                    {
                        throw new ApplicationException($"Failed to subscribe to Notifications using {deviceEnumerator}, hResult: {hResult}");
                    }

                    Log.Debug(() => $"Successfully subscribed to Notifications using {deviceEnumerator}");
                })
                .RetryWithDelay(RetryTimeout)
                .SubscribeToErrors(Log.HandleException)
                .AddTo(Anchors);

            this.WhenAnyValue(x => x.SelectedItem)
                .Where(x => x == null)
                .SubscribeSafe(_ => SelectedItem = WaveOutDevice.DefaultDevice, Log.HandleException)
                .AddTo(Anchors);

            KnownDevices = new AutoCompleteSuggestionProvider<WaveOutDevice>(devices);
        }

        public WaveOutDevice SelectedItem
        {
            get => selectedItem;
            set => this.RaiseAndSetIfChanged(ref selectedItem, value);
        }

        public IReadOnlyObservableCollection<WaveOutDevice> Devices { get; }

        public IComboSuggestionProvider KnownDevices { get; }

        public void SelectById(string deviceId)
        {
            if (SelectedItem?.Id == deviceId)
            {
                return;
            }

            if (string.IsNullOrEmpty(deviceId))
            {
                // No stored id: the effective selection is the default device. Leaving a previous
                // selection in place would show (and a later save would persist) another target's
                // output device for this one
                Log.Debug("Output device id is empty, selecting the default device");
                SelectedItem = WaveOutDevice.DefaultDevice;
                return;
            }

            Log.Debug(() => $"Selecting output device by id {deviceId} out of {devicesSource.Count}");
            var device = devicesSource.Lookup(deviceId);
            // An id that is no longer listed (unplugged, or hidden as a capture mirror) resolves to
            // null, and the null fallback above replaces it with the default device
            SelectedItem = device.HasValue ? device.Value : null;
        }

        private void HandleDevicesUpdate()
        {
            var captureDeviceNames = GetCaptureDeviceNames();
            var waveOutDevices = audioPlayer.GetDevices().ToArray();
            var devices = new List<WaveOutDevice> {WaveOutDevice.DefaultDevice};
            devices.AddRange(waveOutDevices);

            // Render endpoints that exist only in Core Audio (e.g. the Realtek USB headphones): the
            // legacy waveOut mapper does not expose every active endpoint, while Windows' device
            // picker does - such endpoints are listed with the CoreAudioOnly marker number; playback
            // falls back to the default waveOut mapper device (WASAPI is avoided on purpose: starting
            // a WASAPI session on some machines resets the endpoint's master volume - see
            // NotificationSoundPlayer)
            var waveOutProductNames = waveOutDevices
                .Where(x => x.DeviceNumber > 0)
                .Select(x => x.WaveOutCapabilities.ProductName);
            var knownNames = new HashSet<string>(devices.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var deviceName in GetActiveRenderDeviceNames())
            {
                if (NotificationOutputDevices.IsCoreAudioOnly(deviceName, waveOutProductNames) && knownNames.Add(deviceName))
                {
                    devices.Add(new WaveOutDevice
                    {
                        DeviceNumber = NotificationOutputDevices.CoreAudioOnlyDeviceNumber,
                        MultimediaDeviceName = deviceName
                    });
                }
            }

            var listed = devices
                .Where(x => x.DeviceNumber < 0 || !NotificationOutputDeviceFilter.IsCaptureMirror(x.Name, captureDeviceNames))
                .ToDictionary(x => x.Id, x => x, tuple =>
                {
                    Log.Warn($"Conflict between output devices with Id {tuple.key} - ignoring new device, existing device: {tuple.existingValue.Name}, new device: {tuple.newValue.Name}");
                    return tuple.existingValue;
                });
            var devicesToRemove = devicesSource.Items.Where(x => !listed.ContainsKey(x.Id)).ToArray();
            if (devicesToRemove.Any())
            {
                devicesSource.RemoveKeys(devicesToRemove.Select(x => x.Id));
            }

            devicesSource.EditDiff(listed.Values);
        }

        private static List<string> GetCaptureDeviceNames()
        {
            // Enumerated fresh on every refresh: the mirror rule compares against the capture devices
            // that are connected right now (virtual cables come and go)
            using var deviceEnumerator = new MMDeviceEnumerator();
            return CollectFriendlyNames(deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active));
        }

        private static List<string> GetActiveRenderDeviceNames()
        {
            using var deviceEnumerator = new MMDeviceEnumerator();
            return CollectFriendlyNames(deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active));
        }

        private static List<string> CollectFriendlyNames(MMDeviceCollection mmDevices)
        {
            var names = new List<string>();
            foreach (var device in mmDevices)
            {
                try
                {
                    var name = device.FriendlyName;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        names.Add(name);
                    }
                }
                catch (Exception e)
                {
                    // Some endpoints throw on property access (observed for endpoints that are not
                    // really present anymore); they cannot be listed anyway
                    Log.Debug("Failed to read the friendly name of a device endpoint", e);
                }
            }

            mmDevices.DisposeAll((device, ex) => Log.Warn($"Failed to dispose device {new {device, device.FriendlyName}}", ex));
            return names;
        }
    }
}