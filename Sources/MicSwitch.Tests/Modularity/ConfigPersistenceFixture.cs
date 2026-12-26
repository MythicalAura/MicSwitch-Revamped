using System;
using MicSwitch.Modularity;
using Moq;
using NUnit.Framework;
using PoeShared.Modularity;
using PoeShared.Scaffolding;
using Shouldly;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="ConfigPersistence"/> - the shared config-save behavior
    ///     (throttling interval + equality guard) every save pipeline debounces with.
    /// </summary>
    [TestFixture]
    public class ConfigPersistenceFixture
    {
        [Test]
        public void ShouldSkipSaveWhenConfigIsUnchanged()
        {
            var actual = new MicSwitchConfig { NotificationVolume = 0.5f };
            var provider = new Mock<IConfigProvider<MicSwitchConfig>>();
            provider.SetupGet(x => x.ActualConfig).Returns(actual);

            var saved = ConfigPersistence.SaveIfChanged(
                provider.Object, actual.CloneJson(), typeof(ConfigPersistenceFixture).PrepareLogger(), "test config");

            saved.ShouldBeFalse();
            provider.Verify(x => x.Save(It.IsAny<MicSwitchConfig>()), Times.Never);
        }

        [Test]
        public void ShouldSaveWhenConfigDiffers()
        {
            var actual = new MicSwitchConfig { NotificationVolume = 0.5f };
            var provider = new Mock<IConfigProvider<MicSwitchConfig>>();
            provider.SetupGet(x => x.ActualConfig).Returns(actual);

            var modified = actual.CloneJson();
            modified.NotificationVolume = 0.7f;

            var saved = ConfigPersistence.SaveIfChanged(
                provider.Object, modified, typeof(ConfigPersistenceFixture).PrepareLogger(), "test config");

            saved.ShouldBeTrue();
            provider.Verify(x => x.Save(It.Is<MicSwitchConfig>(c => c.NotificationVolume == 0.7f)), Times.Once);
        }

        [Test]
        public void ShouldThrottleSavesWithTheSharedInterval()
        {
            // One shared interval keeps every pipeline (main window, microphone controller,
            // overlay) in sync
            ConfigPersistence.ThrottlingTimeout.ShouldBe(TimeSpan.FromMilliseconds(250));
        }
    }
}