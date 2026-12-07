using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private ForegroundApps? _foregroundApps;
    private bool _manualPause, _sleeping;
    private bool InputsSuspended => _manualPause || _sleeping;
    private bool AutomaticInputAllowed() => !InputsSuspended && !ForegroundMatchesSleepRules();

    private void ApplyAppSleepRules(bool refreshInputs = true)
    {
        if (_settings.SleepApps.Length == 0)
        {
            _foregroundApps?.Dispose();
            _foregroundApps = null;
        }
        else
        {
            _foregroundApps ??= new ForegroundApps(() => SetAppSleep(ForegroundMatchesSleepRules()));
        }
        SetAppSleep(ForegroundMatchesSleepRules(), refreshInputs);
    }

    private bool ForegroundMatchesSleepRules()
    {
        if (_foregroundApps?.Current() is not { } active) return false;
        return _settings.SleepApps.Any(rule => rule.PackageId is { } package
            ? string.Equals(package, active.PackageId, StringComparison.OrdinalIgnoreCase)
            : string.Equals(rule.Executable, active.Executable, StringComparison.OrdinalIgnoreCase));
    }

    private void SetAppSleep(bool sleep, bool refreshInputs = true)
    {
        if (_sleeping == sleep) return;
        _sleeping = sleep;
        if (refreshInputs && !Paused) RefreshInputAvailability();
        else if (_detector is not null) _detector.Enabled = !InputsSuspended;
        _tray?.SetTooltip(TrayTooltip);
    }

    private void RefreshInputAvailability()
    {
        ApplyScreenCorners();
        if (_detector is not null)
        {
            _detector.Enabled = !InputsSuspended;
            if (InputsSuspended) _detector.ResetDrag();
        }
        // Release Windows hotkeys before closing any surfaces. Simply ignoring their messages still
        // takes the keystrokes away from the foreground app.
        RetryWheelShortcut();
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        RetryInputLockShortcut();
        if (InputsSuspended) ReleaseMacros();
        else RegisterSavedMacros();
        ApplyPeekShortcut();
        ApplyTextSnippets();
        if (InputsSuspended)
        {
            EndInputLock();
            _interaction?.CloseWheelOnPause();
            CloseDock();
            CloseScenesPicker();
            CloseMediaWheel();
            CloseQuickToggles();
            CloseClipboardWheel();
            CloseRecentFiles();
            CloseJustDeleted();
            CloseJustClosed();
            CloseTextWheel();
        }
        _settingsVm?.RefreshKeyboardShortcut();
        _settingsVm?.RefreshDockShortcut();
        _settingsVm?.RefreshScenesShortcut();
        _settingsVm?.RefreshMediaWheelShortcut();
    }
}
