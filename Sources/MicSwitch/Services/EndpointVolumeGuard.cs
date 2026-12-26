using System;
using NAudio.CoreAudioApi;
using PoeShared.Logging;

namespace MicSwitch.Services
{
    /// <summary>
    ///     The endpoint-volume surface the <see cref="EndpointVolumeGuard"/> operates on: a thin seam over
    ///     NAudio's <see cref="AudioEndpointVolume"/> so the guard's restore logic can be unit-tested with
    ///     a fake instead of live COM endpoints.
    /// </summary>
    internal interface IEndpointVolume
    {
        float MasterVolumeLevelScalar { get; set; }

        void AddVolumeChangedObserver(Action onVolumeChanged);

        void RemoveVolumeChangedObserver(Action onVolumeChanged);
    }

    /// <summary>
    ///     Adapts NAudio's <see cref="AudioEndpointVolume"/> to <see cref="IEndpointVolume"/>.
    /// </summary>
    internal sealed class AudioEndpointVolumeAdapter : IEndpointVolume
    {
        private readonly AudioEndpointVolume endpointVolume;
        private Action volumeChangedObserver;

        public AudioEndpointVolumeAdapter(MMDevice device)
        {
            endpointVolume = device.AudioEndpointVolume;
        }

        public float MasterVolumeLevelScalar
        {
            get => endpointVolume.MasterVolumeLevelScalar;
            set => endpointVolume.MasterVolumeLevelScalar = value;
        }

        public void AddVolumeChangedObserver(Action onVolumeChanged)
        {
            volumeChangedObserver = onVolumeChanged;
            endpointVolume.OnVolumeNotification += OnVolumeNotification;
        }

        public void RemoveVolumeChangedObserver(Action onVolumeChanged)
        {
            endpointVolume.OnVolumeNotification -= OnVolumeNotification;
            volumeChangedObserver = null;
        }

        private void OnVolumeNotification(AudioVolumeNotificationData data) => volumeChangedObserver?.Invoke();
    }

    /// <summary>
    ///     Snapshots the render endpoint's master volume before a notification playback and restores it if
    ///     anything moves the volume while the notification plays. The MicSwitch process itself never writes
    ///     endpoint volume, but on some machines the audio stack (USB driver firmware, virtual-audio
    ///     middleware) resets the master volume to full scale when a playback session starts, which blasts
    ///     the notification and leaves the user's chosen volume at 100%. The guard listens for the endpoint's
    ///     volume notifications during playback and writes the snapshot back the moment anything moves the
    ///     volume, so a genuine user change outside the playback window is never touched.
    /// </summary>
    internal sealed class EndpointVolumeGuard : IDisposable
    {
        private static readonly IFluentLog Log = typeof(EndpointVolumeGuard).PrepareLogger();

        private readonly IFluentLog log;
        private readonly IEndpointVolume endpointVolume;
        private readonly float snapshot;
        private readonly Action volumeChangedHandler;
        // The volume notifications arrive on NAudio's callback threads while Dispose runs on the playback
        // thread: the restore flag and the whole restore sequence are serialized through this lock so an
        // in-flight callback can never interleave with the dispose-time restore (or with another callback)
        private readonly object syncRoot = new();
        private bool restoring;
        private bool disposed;

        public EndpointVolumeGuard(MMDevice device, IFluentLog log)
        {
            this.log = log;
            try
            {
                endpointVolume = new AudioEndpointVolumeAdapter(device);
                snapshot = endpointVolume.MasterVolumeLevelScalar;
                volumeChangedHandler = OnVolumeChanged;
                endpointVolume.AddVolumeChangedObserver(volumeChangedHandler);
            }
            catch (Exception e)
            {
                // Some virtual endpoints throw on property access; without a volume interface there is nothing to guard
                Log.Debug("Failed to snapshot the output device volume, the guard is inactive", e);
                endpointVolume = null;
            }
        }

        internal EndpointVolumeGuard(IEndpointVolume endpointVolume, IFluentLog log)
        {
            this.log = log;
            this.endpointVolume = endpointVolume;
            snapshot = endpointVolume.MasterVolumeLevelScalar;
            volumeChangedHandler = OnVolumeChanged;
            endpointVolume.AddVolumeChangedObserver(volumeChangedHandler);
        }

        public void Dispose()
        {
            if (endpointVolume == null)
            {
                return;
            }

            lock (syncRoot)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                try
                {
                    endpointVolume.RemoveVolumeChangedObserver(volumeChangedHandler);
                    RestoreIfChanged();
                }
                catch (Exception e)
                {
                    Log.Debug("Failed to restore the output device volume after the notification playback", e);
                }
            }
        }

        private void OnVolumeChanged()
        {
            lock (syncRoot)
            {
                if (disposed || restoring)
                {
                    // The echo of our own restore write (or a late notification after the guard is done)
                    return;
                }

                RestoreIfChanged();
            }
        }

        private void RestoreIfChanged()
        {
            try
            {
                var current = endpointVolume.MasterVolumeLevelScalar;
                if (current.Equals(snapshot))
                {
                    return;
                }

                restoring = true;
                try
                {
                    endpointVolume.MasterVolumeLevelScalar = snapshot;
                }
                finally
                {
                    restoring = false;
                }

                log.Debug(
                    $"Output device master volume moved to {current} during the notification playback, restored to {snapshot}");
            }
            catch (Exception e)
            {
                Log.Debug("Failed to read or restore the output device volume", e);
            }
        }
    }
}
