using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Reactive.Subjects;
using System.Windows.Input;
using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using MicSwitch.Services;
using Moq;
using NUnit.Framework;
using PoeShared.Audio.Models;
using PoeShared.Audio.Services;
using PoeShared.Audio.ViewModels;
using PoeShared.Logging;
using PoeShared.Modularity;
using PoeShared.Prism;
using PoeShared.Scaffolding;
using PoeShared.UI;

namespace MicSwitch.Tests.Services
{
    /// <summary>
    ///     Tests for <see cref="DeviceHotkeyManager"/> - the per-device hotkey binding owner:
    ///     one tracker per bound (device, slot) gesture pair, rebuilt on config changes and
    ///     disposed together with its trackers. Device-controller registration needs live COM
    ///     endpoints and is covered by the isolated smoke run instead.
    /// </summary>
    [TestFixture]
    public class DeviceHotkeyManagerFixture
    {
        private IFluentLog log;
        private Mock<IConfigProvider<MicSwitchHotkeyConfig>> configProvider;
        private Mock<IConfigProvider<MicSwitchConfig>> mainConfigProvider;
        private Mock<IAudioNotificationsManager> notificationsManager;
        private Mock<IWaveOutDeviceSelectorViewModel> outputDeviceSelector;
        private Mock<INotificationSoundPlayer> soundPlayer;
        private Mock<IMMCaptureDeviceProvider> deviceProvider;
        private Mock<IFactory<MultimediaDeviceController, IMMDeviceProvider>> controllerFactory;
        private Mock<IFactory<IHotkeyTracker>> trackerFactory;
        private Mock<IHotkeyConverter> hotkeyConverter;
        private Subject<MicSwitchHotkeyConfig> configChanges;
        private TestDeviceCollection devices;
        private List<Mock<IHotkeyTracker>> createdTrackers;

        [SetUp]
        public void SetUp()
        {
            log = typeof(DeviceHotkeyManagerFixture).PrepareLogger();
            configChanges = new Subject<MicSwitchHotkeyConfig>();
            createdTrackers = new List<Mock<IHotkeyTracker>>();

            configProvider = new Mock<IConfigProvider<MicSwitchHotkeyConfig>>();
            configProvider.Setup(x => x.WhenChanged).Returns(configChanges);

            // The manager plays per-device notifications: a default main config (global values)
            // and a notifications manager that records nothing in these binding-only tests
            mainConfigProvider = new Mock<IConfigProvider<MicSwitchConfig>>();
            mainConfigProvider.SetupGet(x => x.ActualConfig).Returns(new MicSwitchConfig());
            notificationsManager = new Mock<IAudioNotificationsManager>();
            // Playback resolution: an empty selector list and a player that records nothing; these
            // binding-only tests never reach playback
            outputDeviceSelector = new Mock<IWaveOutDeviceSelectorViewModel>();
            outputDeviceSelector.SetupGet(x => x.Devices).Returns(new TestWaveOutDeviceCollection());
            soundPlayer = new Mock<INotificationSoundPlayer>();

            devices = new TestDeviceCollection();
            deviceProvider = new Mock<IMMCaptureDeviceProvider>();
            deviceProvider.SetupGet(x => x.Devices).Returns(devices);

            controllerFactory = new Mock<IFactory<MultimediaDeviceController, IMMDeviceProvider>>();

            trackerFactory = new Mock<IFactory<IHotkeyTracker>>();
            trackerFactory.Setup(x => x.Create()).Returns(() =>
            {
                var tracker = new Mock<IHotkeyTracker>();
                createdTrackers.Add(tracker);
                return tracker.Object;
            });

            hotkeyConverter = new Mock<IHotkeyConverter>();
            // Mirror the real converter: empty/whitespace/"None" strings convert to an empty gesture,
            // anything else to a non-empty one
            hotkeyConverter
                .Setup(x => x.ConvertFromString(It.IsAny<string>()))
                .Returns((string source) => string.IsNullOrWhiteSpace(source) || source.Equals("None", StringComparison.OrdinalIgnoreCase)
                    ? HotkeyGesture.Empty
                    : new HotkeyGesture(Key.M));
        }

        private DeviceHotkeyManager CreateManager(MicSwitchHotkeyConfig config)
        {
            configProvider.SetupGet(x => x.ActualConfig).Returns(config);
            return new DeviceHotkeyManager(
                configProvider.Object,
                mainConfigProvider.Object,
                notificationsManager.Object,
                outputDeviceSelector.Object,
                soundPlayer.Object,
                deviceProvider.Object,
                controllerFactory.Object,
                trackerFactory.Object,
                hotkeyConverter.Object,
                System.Reactive.Concurrency.ImmediateScheduler.Instance);
        }

        [Test]
        public void ShouldCreateOneTrackerPerBoundSlotWithGestures()
        {
            var config = new MicSwitchHotkeyConfig { EnableAdvancedHotkeys = true };
            config.DeviceHotkeys["line-1"] = new DeviceHotkeyBindings
            {
                Hotkey = new HotkeyConfig { Key = "M" },
                HotkeyForMute = new HotkeyConfig { Key = "N" }
                // remaining slots stay empty: no trackers for them
            };
            var manager = CreateManager(config);
            try
            {
                configChanges.OnNext(config);

                Assert.That(createdTrackers, Has.Count.EqualTo(2));
            }
            finally
            {
                manager.Dispose();
            }
        }

        [Test]
        public void ShouldNotCreateTrackerForNoneOrEmptyGestures()
        {
            var config = new MicSwitchHotkeyConfig { EnableAdvancedHotkeys = true };
            config.DeviceHotkeys["line-1"] = new DeviceHotkeyBindings
            {
                Hotkey = new HotkeyConfig { Key = "None", AlternativeKey = null },
                HotkeyForMute = new HotkeyConfig { Key = "" }
            };
            var manager = CreateManager(config);
            try
            {
                configChanges.OnNext(config);

                Assert.That(createdTrackers, Has.Count.EqualTo(0));
            }
            finally
            {
                manager.Dispose();
            }
        }

        [Test]
        public void ShouldNotCreateTrackersForAdditionalSlotsWhenAdvancedHotkeysDisabled()
        {
            // Mirrors the former PrepareTracker behavior: additional hotkeys are only tracked
            // while the "Additional hotkeys" section is enabled
            var config = new MicSwitchHotkeyConfig { EnableAdvancedHotkeys = false };
            config.DeviceHotkeys["line-1"] = new DeviceHotkeyBindings
            {
                Hotkey = new HotkeyConfig { Key = "M" },
                HotkeyForToggle = new HotkeyConfig { Key = "T" },
                HotkeyForMute = new HotkeyConfig { Key = "N" },
                HotkeyForUnmute = new HotkeyConfig { Key = "U" },
                HotkeyForPushToTalk = new HotkeyConfig { Key = "P" },
                HotkeyForPushToMute = new HotkeyConfig { Key = "O" }
            };
            var manager = CreateManager(config);
            try
            {
                configChanges.OnNext(config);

                // only the primary slot is tracked
                Assert.That(createdTrackers, Has.Count.EqualTo(1));
            }
            finally
            {
                manager.Dispose();
            }
        }

        [Test]
        public void ShouldRebuildTrackersOnConfigChange()
        {
            var config = new MicSwitchHotkeyConfig();
            config.DeviceHotkeys["line-1"] = new DeviceHotkeyBindings { Hotkey = new HotkeyConfig { Key = "M" } };
            var manager = CreateManager(config);
            try
            {
                configChanges.OnNext(config);
                Assert.That(createdTrackers, Has.Count.EqualTo(1));

                configChanges.OnNext(config); // same bindings: trackers are rebuilt, not accumulated
                Assert.That(createdTrackers, Has.Count.EqualTo(2));
            }
            finally
            {
                manager.Dispose();
            }
        }

        [Test]
        public void ShouldDisposeAllTrackersOnDispose()
        {
            var config = new MicSwitchHotkeyConfig { EnableAdvancedHotkeys = true };
            config.DeviceHotkeys["line-1"] = new DeviceHotkeyBindings
            {
                Hotkey = new HotkeyConfig { Key = "M" },
                HotkeyForToggle = new HotkeyConfig { Key = "T" }
            };
            var manager = CreateManager(config);
            configChanges.OnNext(config);
            Assert.That(createdTrackers, Has.Count.EqualTo(2));

            manager.Dispose();

            foreach (var tracker in createdTrackers)
            {
                tracker.Verify(x => x.Dispose(), Times.Once);
            }
        }

        /// <summary>
        ///     Minimal <see cref="IReadOnlyObservableCollection{T}"/> for tests: the manager only
        ///     enumerates devices and reacts to add/remove notifications.
        /// </summary>
        private sealed class TestDeviceCollection : IReadOnlyObservableCollection<MMDeviceId>
        {
            private readonly List<MMDeviceId> items = new();

            public event NotifyCollectionChangedEventHandler? CollectionChanged;

            public event PropertyChangedEventHandler? PropertyChanged;

            public MMDeviceId this[int index] => items[index];

            public int Count => items.Count;

            public IEnumerator<MMDeviceId> GetEnumerator() => items.GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

            public void Add(MMDeviceId item)
            {
                items.Add(item);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
            }

            public bool Remove(MMDeviceId item)
            {
                var index = items.IndexOf(item);
                if (index < 0)
                {
                    return false;
                }

                items.RemoveAt(index);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item, index));
                return true;
            }

            public void Clear()
            {
                items.Clear();
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            }
        }

        /// <summary>
        ///     Empty <see cref="IReadOnlyObservableCollection{T}"/> of output devices: the manager only
        ///     looks up the configured output device id in it during playback, which these tests never reach
        /// </summary>
        private sealed class TestWaveOutDeviceCollection : IReadOnlyObservableCollection<WaveOutDevice>
        {
            public event NotifyCollectionChangedEventHandler? CollectionChanged;

            public event PropertyChangedEventHandler? PropertyChanged;

            public WaveOutDevice this[int index] => throw new ArgumentOutOfRangeException(nameof(index));

            public int Count => 0;

            public IEnumerator<WaveOutDevice> GetEnumerator() => Enumerable.Empty<WaveOutDevice>().GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public void Add(WaveOutDevice item) => throw new NotSupportedException();

            public bool Remove(WaveOutDevice item) => false;

            public void Clear()
            {
            }
        }
    }
}
