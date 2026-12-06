using DocuFlow.Conversion;
using DocuFlow.Infrastructure;
using DocuFlow.UI.JustClosed;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _justClosedHotkey;
    private ClosedWindowHistory? _closedHistory;
    private JustClosedWheel? _justClosedWheel;
    private bool _openingClosedTarget;

    private bool JustClosedHasShortcut => _settings.JustClosedShortcutEnabled;
    public bool JustClosedShortcutAvailable => !Paused && _justClosedHotkey?.Registered == true;

    public void RetryJustClosedShortcut() => TryApplyJustClosedShortcut(_settings.JustClosedShortcut);

    public bool TrySetJustClosedShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (JustClosedHasShortcut &&
            ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
             (DockHasShortcut && normalized == _settings.DockShortcut) ||
             (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
             (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
             (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
             (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
             (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
             (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
             (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyJustClosedShortcut(normalized)) return false;
        _settings.JustClosedShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool TryApplyJustClosedShortcut(string combo) =>
        TryApplyLauncherShortcut(ref _justClosedHotkey, combo, JustClosedHasShortcut, OnJustClosedShortcut);

    private void OnJustClosedShortcut()
    {
        if (!AutomaticInputAllowed()) return;
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.JustClosedShortcut) == true) return;
        if (!JustClosedShortcutAvailable || !JustClosedHasShortcut || _readingSelection || _interaction?.IsActive == true) return;
        OpenJustClosed();
    }

    private void ApplyClosedHistory()
    {
        if (Paused || !_settings.JustClosedHistoryEnabled) { StopClosedHistory(); return; }
        if (_closedHistory is { IsAvailable: true }) return;
        _closedHistory?.Dispose();
        _closedHistory = new ClosedWindowHistory(Dispatcher);
    }

    private void StopClosedHistory()
    {
        _closedHistory?.Dispose();
        _closedHistory = null;
    }

    public void OpenJustClosed()
    {
        if (_justClosedWheel is not null) { CloseJustClosed(); return; }
        if (Paused) return;
        CloseDock();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        var wheel = new JustClosedWheel(
            () => !_settings.JustClosedHistoryEnabled ? ClosedHistoryState.Off :
                _closedHistory?.IsAvailable == true ? ClosedHistoryState.Ready : ClosedHistoryState.Unavailable,
            () => _closedHistory?.Items ?? [], OpenClosedTargetAsync,
            () =>
            {
                if (!_settings.JustClosedHistoryEnabled) Update(s => s.JustClosedHistoryEnabled = true);
                else ApplyClosedHistory();
                _settingsVm?.RefreshJustClosedHistory();
            },
            () => _closedHistory?.Clear(), _settings.WheelSize);
        _justClosedWheel = wheel;
        wheel.Closed += (_, _) => _justClosedWheel = null;
        wheel.ShowAt(ScreenInfo.CursorPosition);
    }

    private async Task<ClosedTargetResult> OpenClosedTargetAsync(ClosedTarget item)
    {
        if (Paused || _openingClosedTarget || _closedHistory is not { IsAvailable: true } history || !history.Items.Contains(item))
            return ClosedTargetResult.Failed;
        var result = ClosedTargetResult.Failed;
        _openingClosedTarget = true;
        try { await StaWorker.RunAsync(() => result = ClosedWindowTargets.Open(item), "DocuFlow reopen item"); }
        finally { _openingClosedTarget = false; }
        if (result is ClosedTargetResult.Opened or ClosedTargetResult.Missing) history.Remove(item);
        return result;
    }

    private void CloseJustClosed() => _justClosedWheel?.Dismiss();

    private void ReleaseJustClosedShortcut()
    {
        _justClosedHotkey?.Dispose();
        _justClosedHotkey = null;
    }
}
