using AutoCompleteTextBox.Editors;
using MicSwitch.MainWindow.Models;
using MicSwitch.Modularity;
using MicSwitch.Services;
using NAudio.CoreAudioApi;
using PoeShared.Audio.Models;

namespace MicSwitch.MainWindow.ViewModels;

internal sealed class MicrophoneControllerViewModel : MediaControllerBase<MicSwitchHotkeyConfig>, IMicrophoneControllerViewModel
{
    private readonly IConfigProvider<MicSwitchConfig> configProvider;
    private readonly IConfigProvider<MicSwitchHotkeyConfig> hotkeyConfigProvider;
    private static readonly Binder<MicrophoneControllerViewModel> Binder = new();

    private readonly List<(Func<DeviceHotkeyBindings, HotkeyConfig> Get, Action<DeviceHotkeyBindings, HotkeyConfig> Set, IHotkeyEditorViewModel Editor)> hotkeySlots = new();
    private readonly ObservableCollection<MMDeviceId> selectableDevices = new();

    // Guards the save path while the editors are being reloaded after a device switch or a config save,
    // so reloading never feeds back into a config write
    private bool reloadingHotkeys;

    public MicrophoneControllerViewModel(
        IMMCaptureDeviceProvider deviceProvider,
        IFactory<IMMDeviceControllerEx, IMMDeviceProvider> deviceControllerFactory,
        IFactory<IHotkeyTracker> hotkeyTrackerFactory,
        IFactory<IHotkeyEditorViewModel> hotkeyEditorFactory,
        IConfigProvider<MicSwitchConfig> configProvider,
        IConfigProvider<MicSwitchHotkeyConfig> hotkeyConfigProvider,
        [Dependency(WellKnownSchedulers.UI)] IScheduler uiScheduler) : base(deviceProvider, deviceControllerFactory.Create(deviceProvider), hotkeyTrackerFactory, hotkeyEditorFactory, hotkeyConfigProvider, uiScheduler)
    {
        this.configProvider = configProvider;
        this.hotkeyConfigProvider = hotkeyConfigProvider;

        // The hotkey editors always show and edit the bindings of the currently selected device
        Hotkey = PrepareDeviceHotkey("Mute/Un-mute microphone (selected device)", x => x.Hotkey, (entry, value) => entry.Hotkey = value);
        HotkeyToggle = PrepareDeviceHotkey("Toggle microphone state", x => x.HotkeyForToggle, (entry, value) => entry.HotkeyForToggle = value);
        HotkeyMute = PrepareDeviceHotkey("Mute microphone", x => x.HotkeyForMute, (entry, value) => entry.HotkeyForMute = value);
        HotkeyUnmute = PrepareDeviceHotkey("Un-mute microphone", x => x.HotkeyForUnmute, (entry, value) => entry.HotkeyForUnmute = value);
        HotkeyPushToMute = PrepareDeviceHotkey("Push-To-Mute", x => x.HotkeyForPushToMute, (entry, value) => entry.HotkeyForPushToMute = value);
        HotkeyPushToTalk = PrepareDeviceHotkey("Push-To-Talk", x => x.HotkeyForPushToTalk, (entry, value) => entry.HotkeyForPushToTalk = value);

        ResetAllHotkeysCommand = CommandWrapper.Create<object>(_ => ResetAllHotkeys());

        // Device list shown in the combo: live devices plus devices that only exist in the stored
        // bindings (labelled as disconnected), so their hotkeys stay viewable and editable
        SelectableDevices = new AutoCompleteSuggestionProvider<MMDeviceId>(selectableDevices);
        Devices.ToObservableChangeSet()
            .ObserveOn(uiScheduler)
            .SubscribeSafe(_ => RefreshSelectableDevices(), Log.HandleUiException)
            .AddTo(Anchors);

        hotkeyConfigProvider.ListenTo(x => x.DeviceHotkeys)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(_ => RefreshSelectableDevices(), Log.HandleUiException)
            .AddTo(Anchors);

        Observable.Merge(
                this.WhenAnyValue(x => x.DeviceId).ToUnit(),
                hotkeyConfigProvider.ListenTo(x => x.DeviceHotkeys).ToUnit())
            .ObserveOn(uiScheduler)
            .SubscribeSafe(_ => ReloadDeviceHotkeyEditors(), Log.HandleUiException)
            .AddTo(Anchors);

        // Every config-driven update and save is marshalled to the UI scheduler: a save cascades
        // synchronously through the config provider's events into the device controllers and other
        // operators, so running these pipelines on worker threads races them against each other
        // (and against the UI thread's own saves)
        Observable.Merge(hotkeySlots.Select(slot => slot.Editor.ObservableForProperty(x => x.Properties, skipInitial: true).ToUnit()))
            .Throttle(ConfigThrottlingTimeout)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(() => SaveDeviceHotkeyBindings(), Log.HandleUiException)
            .AddTo(Anchors);

        hotkeyConfigProvider.ListenTo(x => x.MuteMode)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(x =>
            {
                Log.Debug($"Mute mode loaded from config: {x}");
                MuteMode = x;
            }, Log.HandleException)
            .AddTo(Anchors);

        hotkeyConfigProvider.ListenTo(x => x.EnableAdvancedHotkeys)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(x => IsEnabled = x, Log.HandleException)
            .AddTo(Anchors);

        hotkeyConfigProvider.ListenTo(x => x.InitialMicrophoneState)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(x => InitialMicrophoneState = x, Log.HandleException)
            .AddTo(Anchors);

        configProvider.ListenTo(x => x.VolumeControlEnabled)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(x => VolumeControlIsEnabled = x, Log.HandleException)
            .AddTo(Anchors);

        // The device switch itself rebinds the device controllers, so it must not run on a
        // config-refresh thread
        configProvider.ListenTo(x => x.MicrophoneLineId)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(x => DeviceId = x, Log.HandleException)
            .AddTo(Anchors);

        this.WhenAnyValue(x => x.MuteMode, x => x.InitialMicrophoneState)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(_ =>
            {
                Log.Debug($"Processing muteMode: {MuteMode}, {Controller}.Mute: {Controller.Mute}");
                var mute = MuteModePolicy.GetInitialMute(MuteMode, InitialMicrophoneState);
                if (mute.HasValue)
                {
                    Log.Debug($"{MuteMode} mute mode is enabled, {(mute.Value ? "muting" : "un-muting")} microphone");
                    Controller.Mute = mute;
                }
                else
                {
                    Log.Debug($"{MuteMode} enabled, action is not needed");
                }
            }, Log.HandleUiException)
            .AddTo(Anchors);

        Observable.Merge(
                this.ObservableForProperty(x => x.MuteMode, skipInitial: true).ToUnit(),
                this.ObservableForProperty(x => x.IsEnabled, skipInitial: true).ToUnit(),
                this.ObservableForProperty(x => x.InitialMicrophoneState, skipInitial: true).ToUnit())
            .Throttle(ConfigThrottlingTimeout)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(() =>
            {
                var hotkeyConfig = hotkeyConfigProvider.ActualConfig.CloneJson();
                hotkeyConfig.MuteMode = MuteMode;
                hotkeyConfig.EnableAdvancedHotkeys = IsEnabled;
                hotkeyConfig.InitialMicrophoneState = InitialMicrophoneState;
                hotkeyConfigProvider.Save(hotkeyConfig);
            }, Log.HandleUiException)
            .AddTo(Anchors);

        Observable.Merge(
                this.ObservableForProperty(x => x.DeviceId, skipInitial: true).ToUnit(),
                this.ObservableForProperty(x => x.Volume, skipInitial: true).ToUnit(),
                this.ObservableForProperty(x => x.VolumeControlIsEnabled, skipInitial: true).ToUnit())
            .Throttle(ConfigThrottlingTimeout)
            .ObserveOn(uiScheduler)
            .SubscribeSafe(() =>
            {
                var config = configProvider.ActualConfig.CloneJson();
                config.MicrophoneLineId = DeviceId;
                config.VolumeControlEnabled = VolumeControlIsEnabled;
                config.Volume = VolumeControlIsEnabled ? Volume : null;
                configProvider.Save(config);
            }, Log.HandleUiException)
            .AddTo(Anchors);

        if (VolumeControlIsEnabled && configProvider.ActualConfig.Volume != null)
        {
            Log.Debug(() => $"Setting initial Volume of {Controller} to {configProvider.ActualConfig.Volume}");
            Controller.Volume = configProvider.ActualConfig.Volume;
        }

        Controller.WhenAnyValue(x => x.ActiveController)
            .WithPrevious()
            .Subscribe(x =>
            {
                if (x.Current.DeviceId.LineId != MMDeviceId.All.LineId || x.Previous == null)
                {
                    return;
                }

                if (VolumeControlIsEnabled)
                {
                    Log.Debug(() => $"Propagating volume from previous controller {x.Previous}: {x.Previous.Volume}");
                    x.Current.Volume = x.Previous.Volume;
                }

                Log.Debug(() => $"Propagating Mute state from previous controller {x.Previous}: {x.Previous.Mute}");
                x.Current.Mute = x.Previous.Mute;
            }, Log.HandleUiException)
            .AddTo(Anchors);

        Binder.Attach(this).AddTo(Anchors);
    }

    public MuteMode MuteMode { get; set; }

    public IHotkeyEditorViewModel Hotkey { get; }

    public IHotkeyEditorViewModel HotkeyToggle { get; }

    public IHotkeyEditorViewModel HotkeyMute { get; }

    public IHotkeyEditorViewModel HotkeyUnmute { get; }

    public IHotkeyEditorViewModel HotkeyPushToTalk { get; }

    public IHotkeyEditorViewModel HotkeyPushToMute { get; }

    public MicrophoneState InitialMicrophoneState { get; set; }

    /// <summary>
    ///     Suggestions for the microphone combo: live devices plus devices that only exist in the
    ///     stored per-device bindings (suffixed with "(disconnected)"), so stored hotkeys can still
    ///     be reviewed and edited while a device is unplugged.
    /// </summary>
    public IComboSuggestionProvider SelectableDevices { get; }

    public CommandWrapper ResetAllHotkeysCommand { get; }

    private IHotkeyEditorViewModel PrepareDeviceHotkey(
        string description,
        Func<DeviceHotkeyBindings, HotkeyConfig> getter,
        Action<DeviceHotkeyBindings, HotkeyConfig> setter)
    {
        var editor = HotkeyEditorFactory.Create();
        editor.Description = description;
        hotkeySlots.Add((getter, setter, editor));
        editor.AddTo(Anchors);
        return editor;
    }

    private void ReloadDeviceHotkeyEditors()
    {
        var entry = CurrentDeviceBindings();
        reloadingHotkeys = true;
        try
        {
            foreach (var slot in hotkeySlots)
            {
                slot.Editor.Load(slot.Get(entry ?? new DeviceHotkeyBindings()));
            }
        }
        finally
        {
            reloadingHotkeys = false;
        }
    }

    private DeviceHotkeyBindings CurrentDeviceBindings()
    {
        if (DeviceId.IsEmpty)
        {
            return null;
        }

        return hotkeyConfigProvider.ActualConfig.DeviceHotkeys != null &&
               hotkeyConfigProvider.ActualConfig.DeviceHotkeys.TryGetValue(DeviceId.LineId, out var entry)
            ? entry
            : null;
    }

    private void SaveDeviceHotkeyBindings()
    {
        if (reloadingHotkeys || DeviceId.IsEmpty)
        {
            return;
        }

        // The editor round-trip (Load -> Properties -> throttled save) fires on every device switch
        // and config reload: only persist when at least one slot has a real gesture, otherwise
        // unbound devices would accumulate inert all-"None" entries (and phantom "(disconnected)"
        // combo suggestions later on)
        var anyBound = hotkeySlots.Any(
            slot => slot.Editor.Key is { IsEmpty: false } || slot.Editor.AlternativeKey is { IsEmpty: false });

        var config = hotkeyConfigProvider.ActualConfig.CloneJson();
        var bindings = config.DeviceHotkeys ??= new Dictionary<string, DeviceHotkeyBindings>();
        var hasEntry = bindings.TryGetValue(DeviceId.LineId, out var entry);

        if (!anyBound)
        {
            if (hasEntry)
            {
                // All gestures for this device were cleared: drop the entry instead of storing "None"s
                bindings.Remove(DeviceId.LineId);
                hotkeyConfigProvider.Save(config);
                Log.Debug(() => $"Per-device hotkey bindings of '{DeviceId.LineId}' were cleared (no gestures left)");
            }

            return;
        }

        entry ??= new DeviceHotkeyBindings();
        foreach (var slot in hotkeySlots)
        {
            slot.Set(entry, slot.Editor.Properties);
        }

        bindings[DeviceId.LineId] = entry;
        hotkeyConfigProvider.Save(config);
    }

    private void ResetAllHotkeys()
    {
        var config = hotkeyConfigProvider.ActualConfig.CloneJson();
        config.DeviceHotkeys = new Dictionary<string, DeviceHotkeyBindings>();
        hotkeyConfigProvider.Save(config);
        ReloadDeviceHotkeyEditors();
        Log.Info("All per-device hotkey bindings were reset");
    }

    private void RefreshSelectableDevices()
    {
        selectableDevices.Clear();
        foreach (var device in Devices)
        {
            selectableDevices.Add(device);
        }

        var live = new HashSet<string>(Devices.Select(x => x.LineId));
        var bindings = hotkeyConfigProvider.ActualConfig.DeviceHotkeys;
        if (bindings == null)
        {
            return;
        }

        foreach (var lineId in bindings.Keys)
        {
            if (live.Contains(lineId))
            {
                continue;
            }

            selectableDevices.Add(new MMDeviceId(lineId, $"{lineId} (disconnected)"));
        }
    }
}
