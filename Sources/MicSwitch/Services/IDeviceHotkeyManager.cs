using PoeShared.Scaffolding;

namespace MicSwitch.Services
{
    /// <summary>
    ///     Owns the per-device hotkey bindings (see <see cref="MicSwitch.Modularity.MicSwitchHotkeyConfig.DeviceHotkeys"/>).
    ///     Each bound gesture acts only on its own device(s), regardless of which device is selected
    ///     in the settings UI.
    /// </summary>
    internal interface IDeviceHotkeyManager : IDisposableReactiveObject
    {
    }
}
