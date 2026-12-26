using System.Threading;
using MicSwitch.Services;
using NUnit.Framework;
using PoeShared.Audio.Models;
using PoeShared.Scaffolding;
using Shouldly;

namespace MicSwitch.Tests.Services
{
    /// <summary>
    ///     Tests for <see cref="CollectionMMDevicesController"/> - the "All devices"
    ///     controller that keeps a collection of <see cref="IMMDeviceController"/>s in sync.
    ///     Uses the real <see cref="ReadOnlyObservableCollectionEx{T}"/> and a reactive fake
    ///     device controller (INPC is required for the property-change propagation paths).
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class CollectionMMDevicesControllerFixture
    {
        private ReadOnlyObservableCollectionEx<IMMDeviceController> devices;
        private CollectionMMDevicesController controller;

        [SetUp]
        public void SetUp()
        {
            devices = new ReadOnlyObservableCollectionEx<IMMDeviceController>();
            controller = new CollectionMMDevicesController(devices);
        }

        [TearDown]
        public void TearDown()
        {
            controller.Dispose();
            devices.Dispose();
        }

        [Test]
        public void ShouldApplyCurrentStateToNewlyJoinedDevice()
        {
            controller.SynchronizationIsEnabled = true;
            controller.Mute = true;
            controller.Volume = 0.5f;

            var device = CreateDevice("dev-1");
            devices.Add(device);

            device.SynchronizationIsEnabled.ShouldBeTrue();
            device.Mute.ShouldBe(true);
            device.Volume.ShouldBe(0.5f);
        }

        [Test]
        public void ShouldPropagateMuteAndVolumeChangesToAllDevices()
        {
            controller.SynchronizationIsEnabled = true;
            var dev1 = CreateDevice("dev-1");
            var dev2 = CreateDevice("dev-2");
            devices.Add(dev1);
            devices.Add(dev2);

            controller.Mute = true;
            dev1.Mute.ShouldBe(true);
            dev2.Mute.ShouldBe(true);

            controller.Volume = 0.7f;
            dev1.Volume.ShouldBe(0.7f);
            dev2.Volume.ShouldBe(0.7f);

            controller.Mute = false;
            dev1.Mute.ShouldBe(false);
            dev2.Mute.ShouldBe(false);
        }

        [Test]
        public void ShouldNotPropagateChangesWhenSynchronizationIsDisabled()
        {
            // SynchronizationIsEnabled defaults to false
            var device = CreateDevice("dev-1");
            devices.Add(device);

            controller.Mute = true;
            controller.Volume = 0.5f;
            device.Mute.ShouldBeNull();
            device.Volume.ShouldBeNull();

            controller.SynchronizationIsEnabled = true;
            controller.Mute = false;
            device.Mute.ShouldBe(false);
        }

        [Test]
        public void ShouldPropagateDeviceChangesBackToController()
        {
            controller.SynchronizationIsEnabled = true;
            var device = CreateDevice("dev-1");
            devices.Add(device);

            device.Mute = true;
            controller.Mute.ShouldBe(true);

            device.Volume = 0.3f;
            controller.Volume.ShouldBe(0.3f);
        }

        [Test]
        public void ShouldNotPropagateDeviceChangesBackWhenSynchronizationIsDisabled()
        {
            // The device -> controller direction is gated the same way as the controller ->
            // device direction: with synchronization disabled the collection must not rewrite
            // its own Mute/Volume from a device that changes behind its back
            // (SynchronizationIsEnabled defaults to false)
            var device = CreateDevice("dev-1");
            devices.Add(device);

            device.Mute = true;
            device.Volume = 0.3f;
            controller.Mute.ShouldBeNull();
            controller.Volume.ShouldBeNull();

            // once synchronization is on, the same changes propagate again
            controller.SynchronizationIsEnabled = true;
            device.Mute = false;
            controller.Mute.ShouldBe(false);
        }

        [Test]
        public void ShouldNotApplyCollectionStateToNewlyJoinedDeviceWhenSynchronizationIsDisabled()
        {
            // A device joining while synchronization is off keeps its own state: the collection
            // neither pushes its snapshot to the new device nor would it receive updates for it
            controller.Mute = true;
            controller.Volume = 0.5f;

            var device = CreateDevice("dev-1");
            devices.Add(device);

            device.SynchronizationIsEnabled.ShouldBeFalse();
            device.Mute.ShouldBeNull();
            device.Volume.ShouldBeNull();
        }

        [Test]
        public void ShouldAggregateIsConnectedFromDevices()
        {
            controller.IsConnected.ShouldBeFalse();

            var device = CreateDevice("dev-1");
            devices.Add(device);
            controller.IsConnected.ShouldBeFalse();

            device.IsConnected = true;
            controller.IsConnected.ShouldBeTrue();

            device.IsConnected = false;
            controller.IsConnected.ShouldBeFalse();
        }

        private static TestDeviceController CreateDevice(string id) => new()
        {
            DeviceId = new MMDeviceId(id, $"Device {id}")
        };
    }

    /// <summary>
    ///     Reactive fake of <see cref="IMMDeviceController"/> - raises property changed
    ///     notifications so the collection controller's propagation paths can be observed.
    ///     <see cref="DisposableReactiveObject"/> provides Anchors, INPC and Dispose.
    /// </summary>
    internal sealed class TestDeviceController : DisposableReactiveObject, IMMDeviceController
    {
        private bool? mute;
        private float? volume;
        private bool synchronizationIsEnabled;
        private bool isConnected;

        public MMDeviceId DeviceId { get; set; }

        public bool? Mute
        {
            get => mute;
            set => RaiseAndSetIfChanged(ref mute, value);
        }

        public float? Volume
        {
            get => volume;
            set => RaiseAndSetIfChanged(ref volume, value);
        }

        public bool IsConnected
        {
            get => isConnected;
            set => RaiseAndSetIfChanged(ref isConnected, value);
        }

        public bool SynchronizationIsEnabled
        {
            get => synchronizationIsEnabled;
            set => RaiseAndSetIfChanged(ref synchronizationIsEnabled, value);
        }
    }
}