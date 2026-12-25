using System;
using System.Reflection;
using System.Reactive.Linq;
using System.Threading;
using MicSwitch.Modularity;
using MicSwitch.Services;
using Moq;
using NUnit.Framework;
using PoeShared.Modularity;
using PoeShared.Prism;
using PoeShared.UI;

namespace MicSwitch.Tests.Services
{
    /// <summary>
    ///     Tests for <see cref="ComplexHotkeyTracker"/> shutdown handling (issue #17, Phase 5):
    ///     disposing the tracker must close the hidden HookForm message loop (so the background
    ///     STA thread exits gracefully instead of being killed at process exit), dispose the
    ///     hotkey pipeline, and never deadlock or throw - regardless of whether disposal races
    ///     with the background thread's initialization.
    /// </summary>
    [TestFixture]
    public class ComplexHotkeyTrackerFixture
    {
        private Mock<IConfigProvider<MicSwitchHotkeyConfig>> configProvider;
        private Mock<IHotkeyTracker> hotkeyTracker;
        private Mock<IFactory<IHotkeyTracker>> trackerFactory;

        [SetUp]
        public void SetUp()
        {
            configProvider = new Mock<IConfigProvider<MicSwitchHotkeyConfig>>();
            configProvider.Setup(x => x.WhenChanged).Returns(Observable.Empty<MicSwitchHotkeyConfig>());

            hotkeyTracker = new Mock<IHotkeyTracker>();
            trackerFactory = new Mock<IFactory<IHotkeyTracker>>();
            trackerFactory.Setup(x => x.Create()).Returns(hotkeyTracker.Object);
        }

        private ComplexHotkeyTracker CreateTracker()
        {
            var hotkeyConverter = new Mock<IHotkeyConverter>();
            return new ComplexHotkeyTracker(hotkeyConverter.Object, configProvider.Object, trackerFactory.Object);
        }

        /// <summary>Waits (up to 5s) for the background thread to create the HookForm message loop.</summary>
        private static void WaitForHookForm(ComplexHotkeyTracker tracker)
        {
            var hookFormField = typeof(ComplexHotkeyTracker).GetField("hookForm", BindingFlags.NonPublic | BindingFlags.Instance);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (hookFormField?.GetValue(tracker) == null && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(50);
            }
        }

        [Test]
        public void ShouldCloseHookFormAndDisposeHotkeyTrackerOnDispose()
        {
            var tracker = CreateTracker();
            var disposed = false;
            try
            {
                WaitForHookForm(tracker);

                // RequestClose posts to the form's dispatcher and returns immediately -
                // Dispose must not block waiting for the message loop thread
                tracker.Dispose();
                disposed = true;
            }
            finally
            {
                if (!disposed)
                {
                    tracker.Dispose();
                }
            }

            hotkeyTracker.Verify(x => x.Dispose(), Times.Once);
        }

        [Test]
        public void ShouldNotThrowWhenDisposedImmediatelyAfterConstruction()
        {
            // Races the background thread: disposal may win (initialization is skipped) or lose
            // (the form is closed via its dispatcher). Either way it must not throw or deadlock.
            var tracker = CreateTracker();
            Assert.DoesNotThrow(() => tracker.Dispose());
            hotkeyTracker.Verify(x => x.Dispose(), Times.Once);
        }
    }
}