using AutoCompleteTextBox.Editors;
using MicSwitch.MainWindow.Models;

namespace MicSwitch.MainWindow.ViewModels
{
    internal interface IMicrophoneControllerViewModel : IMediaController
    {
        MuteMode MuteMode { get; set; }
        
        IHotkeyEditorViewModel Hotkey { get; }
        
        IHotkeyEditorViewModel HotkeyToggle { get; }
        
        IHotkeyEditorViewModel HotkeyMute { get; }
        
        IHotkeyEditorViewModel HotkeyUnmute { get; }
        
        IHotkeyEditorViewModel HotkeyPushToTalk { get; }
        
        IHotkeyEditorViewModel HotkeyPushToMute { get; }
        
        MicrophoneState InitialMicrophoneState { get; set; }

        /// <summary>
        ///     Suggestions for the microphone combo: live devices plus devices that only exist in the
        ///     stored per-device bindings, so their hotkeys stay editable while a device is absent.
        /// </summary>
        IComboSuggestionProvider SelectableDevices { get; }

        CommandWrapper ResetAllHotkeysCommand { get; }
    }
}