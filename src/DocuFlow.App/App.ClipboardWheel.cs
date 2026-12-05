using DocuFlow.Infrastructure;
using DocuFlow.UI.ClipboardWheel;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private ClipboardWheelHistory? _clipboardHistory;
    private IShortcut? _clipboardWheelHotkey;
    private ClipboardWheelWindow? _clipboardWheel;

    private bool ClipboardHasShortcut => _settings.ClipboardHistoryEnabled && _settings.ClipboardWheelShortcutEnabled;
    public bool ClipboardWheelShortcutAvailable => !Paused && _clipboardWheelHotkey?.Registered == true;
    public bool ClipboardHistoryAvailable => _clipboardHistory?.IsListening == true;

    private void ApplyClipboardHistory()
    {
        if (!_settings.ClipboardHistoryEnabled)
        {
            CloseClipboardWheel();
            _clipboardHistory?.Stop();
            _clipboardHistory?.Clear();
        }
        else if (Paused) _clipboardHistory?.Stop();
        else if (_messages is { } messages)
        {
            _clipboardHistory ??= new ClipboardWheelHistory(messages, () => _copyingSelection);
            _clipboardHistory.Start();
        }
    }

    public void RetryClipboardWheelShortcut()
    {
        if (_settings.ClipboardHistoryEnabled && !Paused && !ClipboardHistoryAvailable) ApplyClipboardHistory();
        TryApplyClipboardWheelShortcut(_settings.ClipboardWheelShortcut);
    }

    public bool TrySetClipboardWheelShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (ClipboardHasShortcut &&
            ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
             (DockHasShortcut && normalized == _settings.DockShortcut) ||
             (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
             (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
             (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
             (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
             (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
             (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
             (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyClipboardWheelShortcut(normalized)) return false;
        _settings.ClipboardWheelShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool TryApplyClipboardWheelShortcut(string combo) =>
        TryApplyLauncherShortcut(ref _clipboardWheelHotkey, combo, ClipboardHasShortcut && ClipboardHistoryAvailable, OnClipboardWheelShortcut);

    private void OnClipboardWheelShortcut()
    {
        if (!AutomaticInputAllowed()) return;
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.ClipboardWheelShortcut) == true) return;
        if (!ClipboardWheelShortcutAvailable || !ClipboardHasShortcut || _readingSelection || _interaction?.IsActive == true) return;
        OpenClipboardWheel(ClipboardPasteTarget.Capture());
    }

    public void OpenClipboardWheel() => OpenClipboardWheel(null);

    private void OpenClipboardWheel(ClipboardPasteTarget? target)
    {
        if (_clipboardWheel is not null) { CloseClipboardWheel(); return; }
        if (Paused || _messages is not { } messages) return;
        CloseDock();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        _clipboardHistory ??= new ClipboardWheelHistory(messages, () => _copyingSelection);
        RetryClipboardWheelShortcut();
        _settingsVm?.RefreshClipboardWheelShortcut();
        var wheel = new ClipboardWheelWindow(_clipboardHistory, _settings.WheelSize, target, AutomaticInputAllowed,
            () => _settings.ClipboardHistoryEnabled,
            () =>
            {
                Update(settings => settings.ClipboardHistoryEnabled = true);
                _settingsVm?.RefreshClipboardWheelShortcut();
            },
            () => _toasts?.ShowMessage(ToastKind.Info, "Ready to paste", "Press Ctrl + V where you want the item.", ScreenInfo.CursorPosition));
        _clipboardWheel = wheel;
        wheel.Closed += (_, _) => _clipboardWheel = null;
        wheel.ShowAt(ScreenInfo.CursorPosition);
    }

    private void CloseClipboardWheel() => _clipboardWheel?.Dismiss();

    private void ReleaseClipboardWheelShortcut()
    {
        _clipboardWheelHotkey?.Dispose();
        _clipboardWheelHotkey = null;
    }
}
