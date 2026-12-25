using MicSwitch.Modularity;
using NUnit.Framework;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="NotificationOutputDeviceFilter"/> - the rule that hides the
    ///     virtual-cable playback endpoints named after capture devices from the notification
    ///     output device list.
    /// </summary>
    [TestFixture]
    public class NotificationOutputDeviceFilterFixture
    {
        private static readonly string[] CaptureDevices =
        {
            "Microphone (Realtek USB Audio)",
            "AI Noise-Canceling Microphone (ASUS Utility)",
            "CABLE Output (VB-Audio Virtual Cable)"
        };

        [Test]
        public void ShouldDetectCaptureMirrorWithSuffix()
        {
            // Elgato Virtual Audio names the playback side of its virtual cable after the capture
            // device it feeds
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "Microphone (Realtek USB Audio) (Elgato Virtual Audio)", CaptureDevices), Is.True);
        }

        [Test]
        public void ShouldDetectCaptureMirrorIgnoringCase()
        {
            // The mirrored name does not always keep the capture device's casing ("Ai" vs "AI")
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "Ai Noise-Canceling Microphone (ASUS Utility) (Elgato Virtual Audio)", CaptureDevices), Is.True);
        }

        [Test]
        public void ShouldNotTreatBarePrefixAsMirror()
        {
            // "Stream Microphone ..." is not the playback side of a capture device named "Stream Mic"
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "Stream Microphone (Realtek USB Audio)", new[] {"Stream Mic"}), Is.False);
        }

        [Test]
        public void ShouldKeepRealOutputs()
        {
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "DELL S2721HGF (NVIDIA High Definition Audio)", CaptureDevices), Is.False);
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "AI Noise-Canceling Speaker (ASUS Utility)", CaptureDevices), Is.False);
        }

        [Test]
        public void ShouldKeepCableInputSide()
        {
            // The render side of VB-Audio's cable is not named after the capture side ("CABLE Output")
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "CABLE Input (VB-Audio Virtual Cable)", CaptureDevices), Is.False);
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "CABLE In 16ch (VB-Audio Virtual Cable)", CaptureDevices), Is.False);
        }

        [Test]
        public void ShouldKeepExactNameMatch()
        {
            // A playback endpoint with exactly the capture device's name is not hidden: the mirror
            // pattern is "<capture name> <suffix>"
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(
                "Microphone (Realtek USB Audio)", CaptureDevices), Is.False);
        }

        [Test]
        public void ShouldTolerateEmptyInputs()
        {
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror(null, CaptureDevices), Is.False);
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror("", CaptureDevices), Is.False);
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror("Anything", null), Is.False);
            Assert.That(NotificationOutputDeviceFilter.IsCaptureMirror("Anything", new[] {null, ""}), Is.False);
        }
    }
}