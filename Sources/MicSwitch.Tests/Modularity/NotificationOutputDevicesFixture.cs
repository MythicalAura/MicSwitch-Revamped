using MicSwitch.Modularity;
using NUnit.Framework;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="NotificationOutputDevices"/> - the mapping between the Core Audio
    ///     render endpoints and the legacy waveOut device list. The two APIs disagree on the set of
    ///     render endpoints (Windows' device picker uses Core Audio), so the selector lists the union
    ///     and marks the Core Audio-only ones as not playable via WaveOut.
    /// </summary>
    [TestFixture]
    public class NotificationOutputDevicesFixture
    {
        private static readonly string[] WaveOutProductNames =
        {
            "Microphone (Realtek USB Audio)",
            "DELL S2721HGF (NVIDIA High Defi",
            "AI-voice (Elgato Virtual Audio)",
            "BenQ GW2480 (NVIDIA High Defini",
            "CABLE Input (VB-Audio Virtual C",
            "Ai Noise-Canceling Microphone (",
            "CABLE In 16ch (VB-Audio Virtual",
            "AI Noise-Canceling Speaker (ASU"
        };

        [Test]
        public void ShouldDetectCoreAudioOnlyEndpoint()
        {
            // The Realtek USB headphones are active in Core Audio but absent from the waveOut mapper
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly(
                "Headphones (Realtek USB Audio)", WaveOutProductNames), Is.True);
        }

        [Test]
        public void ShouldMatchTruncatedWaveOutNames()
        {
            // waveOut product names are truncated: the full Core Audio friendly name starts with it
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly(
                "DELL S2721HGF (NVIDIA High Definition Audio)", WaveOutProductNames), Is.False);
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly(
                "BenQ GW2480 (NVIDIA High Definition Audio)", WaveOutProductNames), Is.False);
        }

        [Test]
        public void ShouldMatchNamesInBothDirections()
        {
            // A waveOut name longer than the Core Audio name (or vice versa) is still the same device
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly(
                "CABLE In 16ch (VB-Audio Virtual Cable)", WaveOutProductNames), Is.False);
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly(
                "CABLE In 16ch", WaveOutProductNames), Is.False);
        }

        [Test]
        public void ShouldNotMatchUnrelatedNames()
        {
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly(
                "Speakers (Sonic Studio Virtual Mixer)", WaveOutProductNames), Is.True);
        }

        [Test]
        public void ShouldTolerateEmptyInputs()
        {
            // A nameless device cannot be listed; an empty waveOut list means every Core Audio
            // endpoint has no counterpart and is listed as Core Audio-only
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly(null, WaveOutProductNames), Is.False);
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly("", WaveOutProductNames), Is.False);
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly("Anything", null), Is.True);
            Assert.That(NotificationOutputDevices.IsCoreAudioOnly("Anything", new[] {null, ""}), Is.True);
        }
    }
}