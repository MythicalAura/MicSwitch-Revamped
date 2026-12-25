using System.Threading;
using System.Threading.Tasks;
using PoeShared.Audio.Services;

namespace MicSwitch.Services
{
    /// <summary>
    ///     Plays notification sounds on a selected output device: the legacy WaveOut path cannot target
    ///     render endpoints that the waveOut mapper does not expose (e.g. the Realtek USB headphones,
    ///     which Windows still lists as an active output), so such devices are played via WASAPI on the
    ///     matching Core Audio endpoint, falling back to the default render endpoint.
    /// </summary>
    internal interface INotificationSoundPlayer
    {
        Task Play(string notificationName, float volume, WaveOutDevice outputDevice);

        Task Play(string notificationName, float volume, WaveOutDevice outputDevice, CancellationToken cancellationToken);
    }
}