using System.ComponentModel;
using System.Diagnostics;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Launchers;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _dockHotkey;
    private DockWindow? _dockWindow;

    public bool DockShortcutAvailable => !Paused && _dockHotkey?.Registered == true;

    public void RetryDockShortcut() => TryApplyDockShortcut(_settings.DockShortcut);

    public bool TrySetDockShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (DockHasShortcut && ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
                                (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
                                (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
                                (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
                                (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
                                (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
                                (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
                                (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
                                (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyDockShortcut(normalized)) return false;
        _settings.DockShortcut = normalized;
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool DockHasShortcut => _settings.DockShortcutEnabled && _settings.DockPins.Length > 0;

    private bool TryApplyDockShortcut(string combo) => TryApplyLauncherShortcut(ref _dockHotkey, combo, DockHasShortcut, OnDockShortcut);

    private bool TryApplyLauncherShortcut(ref IShortcut? registration, string combo, bool enabled, Action callback)
    {
        if (InputsSuspended || !enabled)
        {
            registration?.Dispose();
            registration = null;
            return true;
        }
        if (_messages is null || !KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        if (UsesShortcut(registration, modifiers, key)) return true;
        if (_settings.KeyboardShortcut && _settings.WheelShortcut == combo) return false;
        if (UsesShortcut(_dockHotkey, modifiers, key) || UsesShortcut(_scenesHotkey, modifiers, key) ||
            UsesShortcut(_mediaHotkey, modifiers, key) || UsesShortcut(_quickTogglesHotkey, modifiers, key) ||
            UsesShortcut(_clipboardWheelHotkey, modifiers, key) || UsesShortcut(_recentFilesHotkey, modifiers, key) ||
            UsesShortcut(_justDeletedHotkey, modifiers, key) || UsesShortcut(_justClosedHotkey, modifiers, key) ||
            UsesShortcut(_textWheelHotkey, modifiers, key) || UsesShortcut(_inputLockHotkey, modifiers, key)) return false;
        var replacement = Shortcuts.Claim(_messages, modifiers, key, () => { if (AutomaticInputAllowed()) callback(); },
            () => AutomaticInputAllowed() && !_readingSelection && !_textDialogOpen && _interaction?.IsActive != true);
        if (!replacement.Registered)
        {
            replacement.Dispose();
            return false;
        }
        registration?.Dispose();
        registration = replacement;
        return true;
    }

    private static bool UsesShortcut(IShortcut? registration, uint modifiers, uint key) =>
        registration is { Registered: true } && registration.Modifiers == modifiers && registration.Key == key;

    private void ReleaseDockShortcut()
    {
        _dockHotkey?.Dispose();
        _dockHotkey = null;
    }

    private void OnDockShortcut()
    {
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.DockShortcut) == true) return;
        if (!DockShortcutAvailable || !_settings.DockShortcutEnabled || _readingSelection || _interaction?.IsActive == true) return;
        OpenDock();
    }

    public void OpenDock()
    {
        if (_dockWindow is not null) { CloseDock(); return; }
        if (Paused || _settings.DockPins.Length == 0) return;
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        var window = new DockWindow(_settings.DockPins, LaunchDockPin, () => OpenSettings("Dock"));
        _dockWindow = window;
        window.Closed += (_, _) => _dockWindow = null;
        window.ShowAt(ScreenInfo.CursorPosition);
    }

    private void CloseDock() => _dockWindow?.Dismiss();

    private async void LaunchDockPin(DockPin pin)
    {
        try
        {
            await Task.Run(() => OpenLaunchItem(pin));
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.Warn($"Dock launch failed ({ex.GetType().Name})");
            _toasts.ShowAction(ToastKind.Error, $"Couldn’t open {pin.Name}",
                "Check that the pinned item is available, or edit its address in Dock.", "Open Dock settings",
                () => OpenSettings("Dock"), ScreenInfo.CursorPosition);
        }
    }

    private static void OpenLaunchItem(DockPin pin)
    {
        var target = pin.Normalize() ?? throw new InvalidOperationException("The item is invalid.");
        if ((target.Kind == DockPinKind.Folder && !Directory.Exists(target.Target)) ||
            (target.Kind == DockPinKind.App && !File.Exists(target.Target)))
            throw new FileNotFoundException("The item has moved or is unavailable.");
        var start = new ProcessStartInfo(target.Target) { UseShellExecute = true };
        if (target.Kind == DockPinKind.App && Path.GetExtension(target.Target).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            start.WorkingDirectory = Path.GetDirectoryName(target.Target)!;
        using var process = Process.Start(start);
    }
}
