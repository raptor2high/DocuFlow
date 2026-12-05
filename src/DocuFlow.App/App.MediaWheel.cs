using DocuFlow.Infrastructure;
using DocuFlow.UI.Media;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _mediaHotkey;
    private MediaWheel? _mediaWheel;

    public bool MediaWheelShortcutAvailable => !Paused && _mediaHotkey?.Registered == true;
    private bool MediaHasShortcut => _settings.MediaWheelShortcutEnabled;

    public void RetryMediaWheelShortcut() => TryApplyMediaWheelShortcut(_settings.MediaWheelShortcut);

    public bool TrySetMediaWheelShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (MediaHasShortcut && ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
                                (DockHasShortcut && normalized == _settings.DockShortcut) ||
                                (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
                                (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
                                (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
                                (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
                                (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
                                (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
                                (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyMediaWheelShortcut(normalized)) return false;
        _settings.MediaWheelShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool TryApplyMediaWheelShortcut(string combo) =>
        TryApplyLauncherShortcut(ref _mediaHotkey, combo, MediaHasShortcut, OnMediaWheelShortcut);

    private void OnMediaWheelShortcut()
    {
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.MediaWheelShortcut) == true) return;
        if (!MediaWheelShortcutAvailable || !MediaHasShortcut || _readingSelection || _interaction?.IsActive == true) return;
        OpenMediaWheel();
    }

    public void OpenMediaWheel()
    {
        if (_mediaWheel is not null) { CloseMediaWheel(); return; }
        if (Paused) return;
        CloseDock();
        CloseScenesPicker();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        var wheel = new MediaWheel(_settings.WheelSize);
        _mediaWheel = wheel;
        wheel.Closed += (_, _) => _mediaWheel = null;
        wheel.ShowAt(ScreenInfo.CursorPosition);
    }

    private void CloseMediaWheel() => _mediaWheel?.Dismiss();

    private void ReleaseMediaWheelShortcut()
    {
        _mediaHotkey?.Dispose();
        _mediaHotkey = null;
    }
}
