using MicSwitch.Modularity;
using NAudio.CoreAudioApi;
using PoeShared.Audio.Models;
using PropertyChanged;

namespace MicSwitch.Services
{
    internal sealed class MultimediaDeviceController : DisposableReactiveObject, IMMDeviceController
    {
        private static readonly Binder<MultimediaDeviceController> Binder = new();

        private static readonly IFluentLog Log = typeof(MultimediaDeviceController).PrepareLogger();
        private static readonly TimeSpan SamplingInterval = TimeSpan.FromMilliseconds(50);

        private readonly IMMDeviceProvider deviceProvider;

        // Tracks the last values raised as property-changed notifications so that the 50 ms sampling
        // loop does not churn downstream subscribers when the device state has not actually changed.
        private bool? lastRaisedMute;
        private float? lastRaisedVolume;

        static MultimediaDeviceController()
        {
            Binder.Bind(x => x.MixerControl != null).To(x => x.IsConnected);
        }

        public MultimediaDeviceController(IMMDeviceProvider deviceProvider)
        {
            this.deviceProvider = deviceProvider;

            this.WhenAnyValue(x => x.MixerControl)
                .DisposePrevious()
                .Do(mixer =>
                {
                    if (mixer == null)
                    {
                        if (!DeviceId.IsEmpty)
                        {
                            Log.Info($"Unbound controller from line #{DeviceId}");
                        }
                    }
                    else
                    {
                        Log.Info($"Successfully bound to line #{DeviceId}, volume: {Volume}, isOn: {Mute}");
                    }
                })
                .Select(mixer => mixer != null
                    ? Observable.FromEvent<AudioEndpointVolumeNotificationDelegate, AudioVolumeNotificationData>(
                        h => mixer.AudioEndpointVolume.OnVolumeNotification += h,
                        h => mixer.AudioEndpointVolume.OnVolumeNotification -= h)
                      .StartWith(new AudioVolumeNotificationData(mixer.AudioEndpointVolume.NotificationGuid, mixer.AudioEndpointVolume.Mute, mixer.AudioEndpointVolume.MasterVolumeLevel, new float[0], Guid.Empty))
                    : Observable.Never<AudioVolumeNotificationData>().StartWithDefault())
                .Switch()
                .Sample(SamplingInterval)
                .Where(x => x != null)
                .Do(evt =>
                {
                    if (Log.IsDebugEnabled)
                    {
                        Log.WithSuffix(DeviceId).Debug($"Volume notification: {new { evt.Muted, evt.MasterVolume }}");
                    }
                })
                .SubscribeSafe(Update, Log.HandleException)
                .AddTo(Anchors);

            this.WhenAnyValue(x => x.DeviceId)
                .Select(x => x.IsEmpty ? Observable.Return(default(MMDevice)) : deviceProvider.DevicesById.WatchCurrentValue(x))
                .Switch()
                .Subscribe(x =>
                {
                    Volume = null;
                    Mute = null;
                    // Force the first notification of the newly bound device to be raised
                    lastRaisedVolume = null;
                    lastRaisedMute = null;
                    MixerControl = x;
                }, Log.HandleException)
                .AddTo(Anchors);
            
            Binder.Attach(this).AddTo(Anchors);
            Disposable.Create(() => Log.Debug(() => $"Controller of multimedia device {DeviceId} was disposed")).AddTo(Anchors);
        }

        public MMDevice MixerControl { get; private set; }

        public bool IsConnected { get; [UsedImplicitly] private set; }

        public bool SynchronizationIsEnabled { get; set; }

        [DoNotNotify]
        public float? Volume
        {
            get
            {
                try
                {
                    return MixerControl?.AudioEndpointVolume?.MasterVolumeLevelScalar;
                }
                catch (Exception ex)
                {
                    Log.WithSuffix(DeviceId).Warn("Failed to read Volume from the device (device might be disconnected)", ex);
                    return null;
                }
            }
            set
            {
                if (value == null || value.Equals(Volume))
                {
                    return;
                }
                if (!SynchronizationIsEnabled)
                {
                    // Mute is always applied (see IMMDeviceController docs); volume changes are ignored
                    // when two-way synchronization is disabled. Callers normally guard this themselves,
                    // so this is a defensive no-op rather than a crash.
                    Log.WithSuffix(DeviceId).Warn($"Ignoring volume change to {value.Value}: synchronization is disabled for device {DeviceId}");
                    return;
                }
                
                var endpoint = MixerControl?.AudioEndpointVolume;
                if (endpoint == null)
                {
                    return;
                }

                Log.WithSuffix(DeviceId).Debug($"Setting volume to {value.Value} (current: {Volume})");
                endpoint.MasterVolumeLevelScalar = value.Value;
            }
        }

        public MMDeviceId DeviceId { get; set; }
        
        [DoNotNotify]
        public bool? Mute
        {
            get
            {
                try
                {
                    return MixerControl?.AudioEndpointVolume?.Mute;
                }
                catch (Exception ex)
                {
                    Log.WithSuffix(DeviceId).Warn("Failed to read Mute state from the device (device might be disconnected)", ex);
                    return null;
                }
            }
            set
            {
                if (value == null || value.Equals(Mute))
                {
                    return;
                }
                
                var endpoint = MixerControl?.AudioEndpointVolume;
                if (endpoint == null)
                {
                    return;
                }

                if (value.Value)
                {
                    Log.WithSuffix(DeviceId).Debug($"Disabling mic");
                    endpoint.Mute = true;
                }
                else
                {
                    Log.WithSuffix(DeviceId).Debug($"Enabling mic");
                    endpoint.Mute = false;
                }
            }
        }

        private void Update(AudioVolumeNotificationData data)
        {
            // Device notifications are sampled every 50 ms regardless of whether anything changed.
            // Raise PropertyChanged only for the property whose value actually changed.
            if (lastRaisedMute == null || !lastRaisedMute.Value.Equals(data.Muted))
            {
                lastRaisedMute = data.Muted;
                this.RaisePropertyChanged(nameof(Mute));
            }

            if (lastRaisedVolume == null || !lastRaisedVolume.Value.Equals(data.MasterVolume))
            {
                lastRaisedVolume = data.MasterVolume;
                this.RaisePropertyChanged(nameof(Volume));
            }
        }

        protected override void FormatToString(ToStringBuilder builder)
        {
            base.FormatToString(builder);
            builder.AppendParameter(nameof(DeviceId), DeviceId);
            try
            {
                builder.AppendParameter(nameof(Volume), Volume);
            }
            catch (Exception e)
            {
                builder.AppendParameter(nameof(Volume), $"Error: {e.Message}");
            }
            try
            {
                builder.AppendParameter(nameof(Mute), Mute);
            }
            catch (Exception e)
            {
                builder.AppendParameter(nameof(Mute), $"Error: {e.Message}");
            }
        }
    }
}