using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MicSwitch.Modularity;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using PoeShared.Audio.Services;
using PoeShared.Logging;
using PoeShared.Prism;
using PoeShared.Scaffolding;
using Unity;

namespace MicSwitch.Services
{
    internal sealed class NotificationSoundPlayer : DisposableReactiveObject, INotificationSoundPlayer
    {
        private static readonly IFluentLog Log = typeof(NotificationSoundPlayer).PrepareLogger();

        private readonly ConcurrentDictionary<string, byte[]> knownNotifications = new(StringComparer.OrdinalIgnoreCase);
        private readonly ISoundLibrarySource soundLibrarySource;

        public NotificationSoundPlayer(
            ISoundLibrarySource soundLibrarySource,
            [Dependency(WellKnownSchedulers.Background)] IScheduler bgScheduler)
        {
            Guard.ArgumentNotNull(bgScheduler, nameof(bgScheduler));
            Guard.ArgumentNotNull(soundLibrarySource, nameof(soundLibrarySource));
            this.soundLibrarySource = soundLibrarySource;
            knownNotifications[AudioNotificationType.Silence.ToString()] = Array.Empty<byte>();
        }

        public Task Play(string notificationName, float volume, WaveOutDevice outputDevice)
        {
            return Play(notificationName, volume, outputDevice, CancellationToken.None);
        }

        public Task Play(string notificationName, float volume, WaveOutDevice outputDevice, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(notificationName, nameof(notificationName));
            if (!TryToLoadNotification(notificationName, out var waveData) || waveData.Length == 0)
            {
                Log.Warn($"Unknown or empty notification - {notificationName}, skipping playback");
                return Task.CompletedTask;
            }

            var deviceNumber = outputDevice?.DeviceNumber ?? NotificationOutputDevices.CoreAudioOnlyDeviceNumber;
            var deviceName = outputDevice?.Name;
            Log.Debug(() => $"Playing notification '{notificationName}' ({waveData.Length}b) on output '{deviceName}' (device number: {deviceNumber}, volume: {volume})");
            return Task.Factory.StartNew(
                () => PlayInternal(notificationName, waveData, volume, deviceNumber, deviceName, cancellationToken),
                CancellationToken.None,
                TaskCreationOptions.None,
                TaskScheduler.Default);
        }

        private void PlayInternal(string notificationName, byte[] waveData, float volume, int deviceNumber, string deviceName, CancellationToken cancellationToken)
        {
            try
            {
                using var rawStream = new MemoryStream(waveData);
                using var waveStream = new WaveFileReader(rawStream);
                using var blockAlignedStream = new BlockAlignReductionStream(waveStream);

                // The endpoint the notification sounds near: the named one when it resolves, the
                // default render endpoint otherwise. Guarded for the whole playback because the audio
                // stack on some machines resets its master volume when a playback session starts
                // (see EndpointVolumeGuard)
                using var deviceEnumerator = new MMDeviceEnumerator();
                var renderEndpoint = ResolveRenderEndpoint(deviceEnumerator, deviceName)
                                     ?? deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                using var volumeGuard = new EndpointVolumeGuard(renderEndpoint, Log);
                try
                {
                    // Always the legacy waveOut mapper, the same path the notification preview uses:
                    // starting a WASAPI session on some machines (USB audio drivers, virtual-audio
                    // middleware) resets the endpoint's master volume to full scale and blasts the
                    // notification. Core Audio-only endpoints cannot be targeted via waveOut; like the
                    // preview they fall back to the default mapper device
                    if (deviceNumber == NotificationOutputDevices.CoreAudioOnlyDeviceNumber)
                    {
                        Log.Debug(
                            $"Output '{deviceName}' is not exposed by the waveOut mapper, playing on the default device instead");
                    }

                    using var waveOut = new WaveOut(WaveCallbackInfo.FunctionCallback());
                    if (deviceNumber > 0)
                    {
                        waveOut.DeviceNumber = deviceNumber;
                    }

                    PlayAndWait(waveOut, blockAlignedStream, volume, cancellationToken);
                }
                finally
                {
                    renderEndpoint.Dispose();
                }
            }
            catch (Exception e)
            {
                Log.Debug($"Failed to play notification '{notificationName}' on output '{deviceName}'", e);
            }
        }

        private static void PlayAndWait(IWavePlayer player, IWaveProvider waveStream, float volume, CancellationToken cancellationToken)
        {
            player.Init(waveStream);
            player.Volume = volume;
            var playbackAnchor = new ManualResetEvent(false);
            EventHandler<StoppedEventArgs> playbackStoppedHandler = (sender, args) => playbackAnchor.Set();
            try
            {
                player.PlaybackStopped += playbackStoppedHandler;
                player.Play();
                WaitHandle.WaitAny(new[] { (WaitHandle) playbackAnchor, cancellationToken.WaitHandle });
                if (cancellationToken.IsCancellationRequested)
                {
                    player.Stop();
                }
            }
            finally
            {
                player.PlaybackStopped -= playbackStoppedHandler;
            }
        }

        private static MMDevice ResolveRenderEndpoint(MMDeviceEnumerator deviceEnumerator, string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName))
            {
                return null;
            }

            var endpoints = deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var devices = new List<MMDevice>();
            foreach (var endpoint in endpoints)
            {
                devices.Add(endpoint);
            }

            var matchIndex = devices.FindIndex(x =>
            {
                try
                {
                    return string.Equals(x.FriendlyName, deviceName, StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception e)
                {
                    // Some endpoints throw on property access; they cannot be the match anyway
                    Log.Debug("Failed to read the friendly name of an output endpoint", e);
                    return false;
                }
            });

            // Only the matched endpoint survives: the caller owns it for the duration of the playback
            for (var i = 0; i < devices.Count; i++)
            {
                if (i == matchIndex)
                {
                    continue;
                }

                try
                {
                    devices[i].Dispose();
                }
                catch (Exception e)
                {
                    Log.Warn("Failed to dispose an output endpoint", e);
                }
            }

            return matchIndex < 0 ? null : devices[matchIndex];
        }

        private bool TryToLoadNotification(string notificationName, out byte[] waveData)
        {
            if (knownNotifications.TryGetValue(notificationName, out waveData))
            {
                return true;
            }

            if (soundLibrarySource.TryToLoadSourceByName(notificationName, out waveData))
            {
                knownNotifications[notificationName] = waveData;
                return true;
            }

            waveData = null;
            return false;
        }
    }
}