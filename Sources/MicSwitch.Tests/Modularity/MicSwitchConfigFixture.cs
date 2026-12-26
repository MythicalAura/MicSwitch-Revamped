using MicSwitch.Modularity;
using Newtonsoft.Json;
using NUnit.Framework;
using Shouldly;

namespace MicSwitch.Tests.Modularity
{
    /// <summary>
    ///     Tests for <see cref="MicSwitchConfig"/> - the JSON tolerance of the main config:
    ///     hand-edited files may carry explicit nulls for fields the app itself never writes.
    /// </summary>
    [TestFixture]
    public class MicSwitchConfigFixture
    {
        [Test]
        public void ShouldKeepNotificationDefaultsWhenFileCarriesExplicitNull()
        {
            // Notifications is a non-nullable struct: Json.NET rejects an explicit JSON null by
            // default (the whole load fails and the app falls back to a fresh default config,
            // losing every other setting). The null-tolerant attribute keeps the defaults.
            var config = JsonConvert.DeserializeObject<MicSwitchConfig>("{\"Notifications\": null}");

            config.ShouldNotBeNull();
            config.Notifications.On.ShouldBe("Beep300");
            config.Notifications.Off.ShouldBe("Beep750");
            config.NotificationVolume.ShouldBe(1);
            config.DeviceNotifications.ShouldNotBeNull();
        }

        [Test]
        public void ShouldDeserializeNotificationValuesWhenPresent()
        {
            var config = JsonConvert.DeserializeObject<MicSwitchConfig>(
                "{\"Notifications\": {\"On\": \"MyOn\", \"Off\": \"MyOff\"}, \"NotificationVolume\": 0.4}");

            config.Notifications.On.ShouldBe("MyOn");
            config.Notifications.Off.ShouldBe("MyOff");
            config.NotificationVolume.ShouldBe(0.4f);
        }
    }
}