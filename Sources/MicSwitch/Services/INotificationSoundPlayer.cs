using System.Threading;
using System.Threading.Tasks;
using PoeShared.Audio.Services;

namespace MicSwitch.Services
{
    /// <summary>
    ///     Plays notification sounds on a selected output device through the legacy waveOut mapper - the
    ///     same path the notification preview uses. Starting a WASAPI session on some machines (USB audio
    ///     drivers, virtual-audio middleware) resets the endpoint's master volume to full scale and blasts
    ///     the notification, so waveOut is used throughout; render endpoints the waveOut mapper does not
    ///     expose (e.g. the Realtek USB headphones) fall back to the default mapper device.
    /// </summary>
    internal interface INotificationSoundPlayer
    {
        Task Play(string notificationName, float volume, WaveOutDevice outputDevice);

        Task Play(string notificationName, float volume, WaveOutDevice outputDevice, CancellationToken cancellationToken);
    }
}