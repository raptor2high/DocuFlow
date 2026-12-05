using DocuFlow.Infrastructure;
using DocuFlow.UI.QuickToggles;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _quickTogglesHotkey;
    private QuickTogglesWheel? _quickTogglesWheel;
    private readonly StayAwake _stayAwake = new();

    public bool QuickTogglesShortcutAvailable => !Paused && _quickTogglesHotkey?.Registered == true;
    private bool QuickTogglesHaveShortcut => _settings.QuickTogglesShortcutEnabled;

    public void RetryQuickTogglesShortcut() => TryApplyQuickTogglesShortcut(_settings.QuickTogglesShortcut);

    public bool TrySetQuickTogglesShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (QuickTogglesHaveShortcut &&
            ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
             (DockHasShortcut && normalized == _settings.DockShortcut) ||
             (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
             (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
             (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
             (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
             (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
             (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
             (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyQuickTogglesShortcut(normalized)) return false;
        _settings.QuickTogglesShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool TryApplyQuickTogglesShortcut(string combo) =>
        TryApplyLauncherShortcut(ref _quickTogglesHotkey, combo, QuickTogglesHaveShortcut, OnQuickTogglesShortcut);

    private void OnQuickTogglesShortcut()
    {
        if (!AutomaticInputAllowed()) return;
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.QuickTogglesShortcut) == true) return;
        if (!QuickTogglesShortcutAvailable || !QuickTogglesHaveShortcut || _readingSelection || _interaction?.IsActive == true) return;
        OpenQuickToggles();
    }

    public void OpenQuickToggles()
    {
        if (_quickTogglesWheel is not null) { CloseQuickToggles(); return; }
        if (Paused) return;
        CloseDock();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        string? shortcut = QuickTogglesShortcutAvailable ? KeyCombo.Display(_settings.QuickTogglesShortcut) : null;
        var wheel = new QuickTogglesWheel(_stayAwake, _settings.WheelSize, shortcut, _settings.TriggerKey);
        _quickTogglesWheel = wheel;
        wheel.Closed += (_, _) => _quickTogglesWheel = null;
        wheel.ShowAt(ScreenInfo.CursorPosition);
    }

    private void CloseQuickToggles() => _quickTogglesWheel?.Dismiss();

    private void ReleaseQuickTogglesShortcut()
    {
        _quickTogglesHotkey?.Dispose();
        _quickTogglesHotkey = null;
    }
}
