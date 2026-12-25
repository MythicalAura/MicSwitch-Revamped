using PoeShared.Audio.Models;

namespace MicSwitch.Services
{
    internal interface IMMDeviceController : IDisposableReactiveObject
    {
        MMDeviceId DeviceId { get; set; }

        bool? Mute { get; set; }

        float? Volume { get; set; }
        
        bool IsConnected { get; }
        
        /// <summary>
        /// If true, the controller applies two-way synchronization of the volume state.
        /// Note: <see cref="Mute"/> is always applied to the device regardless of this flag -
        /// muting must stay responsive for push-to-talk / push-to-mute hotkeys.
        /// Setting <see cref="Volume"/> while synchronization is disabled is a logged no-op.
        /// </summary>
        bool SynchronizationIsEnabled { get; set; }
    }
}