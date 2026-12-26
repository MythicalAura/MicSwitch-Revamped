using MicSwitch.Modularity;
using NUnit.Framework;
using Shouldly;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="PublicVersion"/> - the shared public version formatter
    ///     (window title, "already running" notice).
    /// </summary>
    [TestFixture]
    public class PublicVersionFixture
    {
        [Test]
        public void ShouldDropTrailingZeroRevision()
        {
            // The internal four-part assembly numbering never leaks into the UI
            PublicVersion.Format(new System.Version(0, 1, 2, 0)).ShouldBe("0.1.2");
        }

        [Test]
        public void ShouldKeepMeaningfulRevision()
        {
            PublicVersion.Format(new System.Version(1, 2, 3, 4)).ShouldBe("1.2.3.4");
        }

        [Test]
        public void ShouldReturnNullForNullVersion()
        {
            PublicVersion.Format(null).ShouldBeNull();
        }
    }
}