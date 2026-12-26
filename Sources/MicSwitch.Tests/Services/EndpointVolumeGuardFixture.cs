using System;
using MicSwitch.Services;
using NUnit.Framework;
using PoeShared.Scaffolding;
using Shouldly;

namespace MicSwitch.Tests.Services
{
    /// <summary>
    ///     Tests for <see cref="EndpointVolumeGuard"/> - the snapshot/restore safety net around a
    ///     notification playback, exercised through the <see cref="IEndpointVolume"/> seam with a
    ///     fake instead of live COM endpoints.
    /// </summary>
    [TestFixture]
    public class EndpointVolumeGuardFixture
    {
        [Test]
        public void ShouldRestoreVolumeWhenItMovesDuringPlayback()
        {
            var fake = new FakeEndpointVolume(0.5f);
            using var guard = new EndpointVolumeGuard(fake, typeof(EndpointVolumeGuardFixture).PrepareLogger());

            fake.SimulateExternalChange(1.0f);

            // the moment the volume moved, the snapshot was written back
            fake.MasterVolumeLevelScalar.ShouldBe(0.5f);
            fake.WriteCount.ShouldBe(1);
        }

        [Test]
        public void ShouldNotWriteWhenVolumeIsUnchanged()
        {
            var fake = new FakeEndpointVolume(0.5f);
            using var guard = new EndpointVolumeGuard(fake, typeof(EndpointVolumeGuardFixture).PrepareLogger());

            // a notification fires but the value did not move: nothing to restore
            fake.SimulateExternalChange(0.5f);

            fake.WriteCount.ShouldBe(0);
        }

        [Test]
        public void ShouldRestoreVolumeOnDisposeWhenItMoved()
        {
            var fake = new FakeEndpointVolume(0.5f);
            var guard = new EndpointVolumeGuard(fake, typeof(EndpointVolumeGuardFixture).PrepareLogger());

            // moved without a notification (e.g. a stack that resets the volume silently)
            fake.MoveWithoutNotification(1.0f);
            guard.Dispose();

            fake.MasterVolumeLevelScalar.ShouldBe(0.5f);
            fake.WriteCount.ShouldBe(1);
        }

        [Test]
        public void ShouldNotRestoreAfterDispose()
        {
            var fake = new FakeEndpointVolume(0.5f);
            var guard = new EndpointVolumeGuard(fake, typeof(EndpointVolumeGuardFixture).PrepareLogger());
            guard.Dispose();

            // a genuine user change outside the playback window is never touched
            fake.SimulateExternalChange(1.0f);

            fake.MasterVolumeLevelScalar.ShouldBe(1.0f);
            fake.WriteCount.ShouldBe(0);
        }

        [Test]
        public void ShouldRestoreOnlyOnceOnRepeatedDispose()
        {
            var fake = new FakeEndpointVolume(0.5f);
            var guard = new EndpointVolumeGuard(fake, typeof(EndpointVolumeGuardFixture).PrepareLogger());

            fake.MoveWithoutNotification(1.0f);
            guard.Dispose();
            guard.Dispose();

            fake.MasterVolumeLevelScalar.ShouldBe(0.5f);
            fake.WriteCount.ShouldBe(1);
        }

        [Test]
        public void ShouldNotLoopOnTheRestoreEcho()
        {
            // The fake raises the volume-changed notification on every write (like NAudio does):
            // the guard's own restore write echoes back into its handler. The restoring flag must
            // filter the echo instead of restoring again (which would loop forever)
            var fake = new FakeEndpointVolume(0.5f);
            using var guard = new EndpointVolumeGuard(fake, typeof(EndpointVolumeGuardFixture).PrepareLogger());

            fake.SimulateExternalChange(1.0f);

            fake.MasterVolumeLevelScalar.ShouldBe(0.5f);
            // exactly one write: the restore itself (the echo must not produce a second one)
            fake.WriteCount.ShouldBe(1);
        }

        /// <summary>
        ///     Fake of <see cref="IEndpointVolume"/>: every write raises the volume-changed
        ///     notification (mimicking NAudio's echo behavior), so the guard's filtering can be
        ///     observed without live COM endpoints.
        /// </summary>
        private sealed class FakeEndpointVolume : IEndpointVolume
        {
            private float volume;
            private Action observer;

            public FakeEndpointVolume(float initialVolume)
            {
                volume = initialVolume;
            }

            public int WriteCount { get; private set; }

            public float MasterVolumeLevelScalar
            {
                get => volume;
                set
                {
                    volume = value;
                    WriteCount++;
                    observer?.Invoke();
                }
            }

            public void AddVolumeChangedObserver(Action onVolumeChanged) => observer += onVolumeChanged;

            public void RemoveVolumeChangedObserver(Action onVolumeChanged) => observer -= onVolumeChanged;

            /// <summary>An external change (user, audio stack) that raises the notification</summary>
            public void SimulateExternalChange(float newValue)
            {
                volume = newValue;
                observer?.Invoke();
            }

            /// <summary>A change without a notification (the dispose-time restore path)</summary>
            public void MoveWithoutNotification(float newValue)
            {
                volume = newValue;
            }
        }
    }
}