using System;
using NAudio.CoreAudioApi;
using PoeShared.Logging;

namespace MicSwitch.Services
{
    /// <summary>
    ///     Snapshots the render endpoint's master volume before a notification playback and restores it if the
    ///     volume changes while the notification plays. The MicSwitch process itself never writes endpoint
    ///     volume, but on some machines the audio stack (USB driver firmware, virtual-audio middleware) resets
    ///     the master volume to full scale the moment a WASAPI playback session starts, which blasts the
    ///     notification and leaves the user's chosen volume at 100%. The guard listens for the endpoint's
    ///     volume notifications during playback and writes the snapshot back the moment anything moves the
    ///     volume, so a genuine user change outside the playback window is never touched.
    /// </summary>
    internal sealed class EndpointVolumeGuard : IDisposable
    {
        private static readonly IFluentLog Log = typeof(EndpointVolumeGuard).PrepareLogger();

        private readonly IFluentLog log;
        private readonly AudioEndpointVolume endpointVolume;
        private readonly float snapshot;
        private readonly AudioEndpointVolumeNotificationDelegate volumeChangedHandler;
        private bool restoring;

        public EndpointVolumeGuard(MMDevice device, IFluentLog log)
        {
            this.log = log;
            try
            {
                endpointVolume = device.AudioEndpointVolume;
                snapshot = endpointVolume.MasterVolumeLevelScalar;
            }
            catch (Exception e)
            {
                // Some virtual endpoints throw on property access; without a volume interface there is nothing to guard
                Log.Debug("Failed to snapshot the output device volume, the guard is inactive", e);
                return;
            }

            volumeChangedHandler = OnVolumeChanged;
            endpointVolume.OnVolumeNotification += volumeChangedHandler;
        }

        public void Dispose()
        {
            if (endpointVolume == null)
            {
                return;
            }

            try
            {
                endpointVolume.OnVolumeNotification -= volumeChangedHandler;
                RestoreIfChanged();
            }
            catch (Exception e)
            {
                Log.Debug("Failed to restore the output device volume after the notification playback", e);
            }
        }

        private void OnVolumeChanged(AudioVolumeNotificationData notificationData)
        {
            if (restoring)
            {
                // The echo of our own restore write
                return;
            }

            RestoreIfChanged();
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