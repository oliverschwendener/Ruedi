using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Ruedi.Core.Hotkeys;
using Ruedi.Services;
using Ruedi.ViewModels;

namespace Ruedi;

/// <summary>Records a new activation shortcut. The current hotkey is suspended while the dialog is open.</summary>
public sealed partial class ShortcutDialog : ContentDialog, IDisposable
{
    private readonly SettingsViewModel _viewModel;
    private readonly HotkeyRecorder _recorder;
    private HotkeyGesture? _pending;

    internal ShortcutDialog(SettingsViewModel viewModel, nint ownerWindow)
    {
        _viewModel = viewModel;
        InitializeComponent();

        _recorder = new HotkeyRecorder(ownerWindow);
        _recorder.GestureRecorded += (_, gesture) => OnGestureRecorded(gesture);

        Opened += (_, _) =>
        {
            _viewModel.BeginShortcutEdit();
            OnGestureRecorded(_viewModel.ConfiguredShortcut);
            _recorder.Start();
        };
        Closed += (_, _) => Dispose();

        SecondaryButtonClick += (_, _) => _pending = HotkeyGesture.Default;
    }

    /// <summary>The shortcut to apply, or null when the dialog was cancelled.</summary>
    internal HotkeyGesture? Result { get; private set; }

    public new async Task<ContentDialogResult> ShowAsync()
    {
        var result = await base.ShowAsync();
        Result = result is ContentDialogResult.Primary or ContentDialogResult.Secondary ? _pending : null;
        return result;
    }

    private void OnGestureRecorded(HotkeyGesture gesture)
    {
        KeysPreview.ItemsSource = Loc.KeyParts(gesture);

        if (gesture.VirtualKey == 0)
        {
            // Only modifiers held so far: wait for the actual key.
            SetValidation(null, InfoBarSeverity.Informational);
            IsPrimaryButtonEnabled = false;
            return;
        }

        if (!gesture.IsValidGlobalHotkey)
        {
            SetValidation(Loc.Get("ShortcutDialog_Invalid"), InfoBarSeverity.Error);
            IsPrimaryButtonEnabled = false;
            return;
        }

        if (!_viewModel.IsShortcutAvailable(gesture))
        {
            SetValidation(Loc.Format("ShortcutDialog_InUse", Loc.Shortcut(gesture)), InfoBarSeverity.Warning);
            IsPrimaryButtonEnabled = false;
            return;
        }

        SetValidation(null, InfoBarSeverity.Success);
        _pending = gesture;
        IsPrimaryButtonEnabled = true;

        // While only modifiers were held, Save was disabled and focus moved on to Reset;
        // put it back so Enter saves the shortcut that was just recorded.
        if (GetTemplateChild("PrimaryButton") is Button save)
        {
            save.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>Removes the keyboard hook; also called automatically when the dialog closes.</summary>
    public void Dispose() => _recorder.Dispose();

    private void SetValidation(string? message, InfoBarSeverity severity)
    {
        ValidationBar.Message = message ?? string.Empty;
        ValidationBar.Severity = severity;
        ValidationBar.IsOpen = message is not null;
    }
}
