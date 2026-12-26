using System;
using System.Threading;
using System.Threading.Tasks;
using MicSwitch.Modularity;
using MicSwitch.Services;
using Moq;
using NUnit.Framework;
using PoeShared.Audio.Services;
using Shouldly;

namespace MicSwitch.Tests.Services
{
    /// <summary>
    ///     Tests for <see cref="NotificationSoundPlayer"/> decision logic that does not need live
    ///     audio hardware: the notification cache, the skip rules (unknown/empty wave data), the
    ///     cancellation contract (a cancelled token never reaches the playback delegate, so no COM
    ///     endpoint is touched) and the waveOut device-number resolution. Actual WaveOut playback
    ///     needs live endpoints and is covered by the isolated smoke run instead.
    /// </summary>
    [TestFixture]
    public class NotificationSoundPlayerFixture
    {
        private Mock<ISoundLibrarySource> soundLibrary;
        private NotificationSoundPlayer player;

        [SetUp]
        public void SetUp()
        {
            soundLibrary = new Mock<ISoundLibrarySource>();
            player = new NotificationSoundPlayer(soundLibrary.Object);
        }

        private void SetupLibraryReturns(string name, byte[] data, bool succeed = true)
        {
            soundLibrary
                .Setup(x => x.TryToLoadSourceByName(name, out It.Ref<byte[]>.IsAny))
                .Returns((string _, out byte[] result) =>
                {
                    result = data;
                    return succeed;
                });
        }

        [Test]
        public void ShouldSkipPlaybackForUnknownNotification()
        {
            soundLibrary
                .Setup(x => x.TryToLoadSourceByName("Nope", out It.Ref<byte[]>.IsAny))
                .Returns((string _, out byte[] result) =>
                {
                    result = null;
                    return false;
                });

            var task = player.Play("Nope", 1f, WaveOutDevice.DefaultDevice);

            // completed synchronously: nothing was scheduled, no endpoint was touched
            task.IsCompleted.ShouldBeTrue();
            soundLibrary.Verify(x => x.TryToLoadSourceByName("Nope", out It.Ref<byte[]>.IsAny), Times.Once);
        }

        [Test]
        public void ShouldNotCacheUnknownNotifications()
        {
            soundLibrary
                .Setup(x => x.TryToLoadSourceByName("Nope", out It.Ref<byte[]>.IsAny))
                .Returns((string _, out byte[] result) =>
                {
                    result = null;
                    return false;
                });

            player.Play("Nope", 1f, WaveOutDevice.DefaultDevice);
            player.Play("Nope", 1f, WaveOutDevice.DefaultDevice);

            // a miss is not cached: every play asks the library again
            soundLibrary.Verify(x => x.TryToLoadSourceByName("Nope", out It.Ref<byte[]>.IsAny), Times.Exactly(2));
        }

        [Test]
        public void ShouldSkipPlaybackForEmptyWaveData()
        {
            // "Silence" is preloaded with an empty buffer: playback is skipped without a library hit
            var task = player.Play("Silence", 1f, WaveOutDevice.DefaultDevice);

            task.IsCompleted.ShouldBeTrue();
            soundLibrary.Verify(x => x.TryToLoadSourceByName("Silence", out It.Ref<byte[]>.IsAny), Times.Never);
        }

        [Test]
        public void ShouldCacheLoadedNotificationData()
        {
            var data = new byte[] { 1, 2, 3, 4 };
            SetupLibraryReturns("Beep300", data);

            player.TryToLoadNotification("Beep300", out var first).ShouldBeTrue();
            player.TryToLoadNotification("Beep300", out var second).ShouldBeTrue();

            first.ShouldBeSameAs(data);
            second.ShouldBeSameAs(data);
            // the second lookup was served from the cache
            soundLibrary.Verify(x => x.TryToLoadSourceByName("Beep300", out It.Ref<byte[]>.IsAny), Times.Once);
        }

        [Test]
        public void ShouldCancelPlaybackBeforeTouchingAudioHardware()
        {
            SetupLibraryReturns("Beep300", new byte[] { 1, 2, 3, 4 });
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var task = player.Play("Beep300", 1f, WaveOutDevice.DefaultDevice, cts.Token);

            // the cancellation token gates the queued work: the playback delegate never runs,
            // so no COM endpoint or WaveOut device is created
            task.IsCanceled.ShouldBeTrue();
        }

        [Test]
        public void ShouldResolveWaveOutDeviceNumber()
        {
            // no selection: the CoreAudioOnly marker, which maps to the mapper default during playback
            NotificationSoundPlayer.ResolveDeviceNumber(null).ShouldBe(NotificationOutputDevices.CoreAudioOnlyDeviceNumber);
            // the default device keeps its -1 (the waveOut mapper's own default)
            NotificationSoundPlayer.ResolveDeviceNumber(WaveOutDevice.DefaultDevice).ShouldBe(-1);
            // a real device keeps its number
            NotificationSoundPlayer.ResolveDeviceNumber(new WaveOutDevice {DeviceNumber = 3}).ShouldBe(3);
        }
    }
}