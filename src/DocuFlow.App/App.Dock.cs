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
    private DockRadialWindow? _dockWindow;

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
        var window = new DockRadialWindow(_settings.DockPins, _settings.WheelSize, LaunchDockPin);
        _dockWindow = window;
        window.Closed += (_, _) => _dockWindow = null;
        window.ShowAt(ScreenInfo.CursorPosition);
    }

    private void CloseDock() => _dockWindow?.Dismiss();

    public async void LaunchDockPin(DockPin pin)
    {
        if (Paused || pin.Kind == DockPinKind.Group) return;
        try
        {
            if (pin.Kind == DockPinKind.App && pin.Target.StartsWith(DockPin.AppFolder, StringComparison.OrdinalIgnoreCase))
                OpenDockAppId(pin);
            else
                await Task.Run(() =>
                {
                    if (!TryOpenSpotifyPlaylist(pin)) OpenLaunchItem(pin);
                });
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            Log.Warn($"Dock launch failed ({ex.GetType().Name})");
            _toasts.ShowAction(ToastKind.Error, $"Couldn’t open {pin.Name}",
                "Check that the pinned item is available, or edit its address in Dock.", "Open Dock settings",
                () => OpenSettings("Dock"), ScreenInfo.CursorPosition);
        }
    }

    private static bool TryOpenSpotifyPlaylist(DockPin pin)
    {
        if (pin.Kind != DockPinKind.Website || pin.Browser is not null ||
            !Uri.TryCreate(pin.Target, UriKind.Absolute, out var url) || !url.Host.Equals("open.spotify.com", StringComparison.OrdinalIgnoreCase))
            return false;
        var segments = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments is not ["playlist", var id] || id.Length != 22 || !id.All(char.IsAsciiLetterOrDigit)) return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo($"spotify:playlist:{id}") { UseShellExecute = true });
            return true;
        }
        catch (Win32Exception) { return false; }
    }

    public string? SaveDockSetup(DockPin[] pins, string? shortcut)
    {
        if (pins.Length == 0) return "Choose at least one item for your Dock.";
        var staged = _settings.Clone();
        staged.DockPins = pins;
        staged.DockShortcutEnabled = shortcut is not null;
        if (shortcut is not null) staged.DockShortcut = shortcut;
        staged.Normalize();
        if (staged.DockPins.Length != pins.Length) return "Check the items in your Dock and try again.";
        if (shortcut is not null && (!KeyCombo.TryParseWheelShortcut(shortcut, out _, out _) ||
            (ShortcutMacro.IsAvailable && staged.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == staged.DockShortcut)) ||
            !TryApplyLauncherShortcut(ref _dockHotkey, staged.DockShortcut, true, OnDockShortcut)))
            return "That shortcut is in use. Choose a different key or save with the key off.";
        try { _store.Save(staged); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RetryDockShortcut();
            Log.Error("Could not save the Dock", ex);
            return "DocuFlow couldn’t save your Dock. Try again.";
        }
        _settings.DockPins = staged.DockPins;
        _settings.DockShortcut = staged.DockShortcut;
        _settings.DockShortcutEnabled = staged.DockShortcutEnabled;
        CloseDock();
        RetryDockShortcut();
        return null;
    }

    private static void OpenDockAppId(DockPin pin)
    {
        var target = pin.Normalize() ?? throw new InvalidOperationException("The app is invalid.");
        string appId = target.Target[DockPin.AppFolder.Length..];
        if (appId.Contains('!'))
        {
            if (ClosedWindowTargets.Open(new(ClosedTargetKind.PackagedApp, appId, target.Name, "")) != ClosedTargetResult.Opened)
                throw new IOException("The app is unavailable.");
            return;
        }
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        dynamic? shell = shellType is null ? null : Activator.CreateInstance(shellType);
        dynamic? app = shell?.NameSpace("shell:AppsFolder")?.ParseName(appId);
        if (app is null) throw new IOException("The app is unavailable.");
        app.InvokeVerb("open");
    }

    private static void OpenLaunchItem(DockPin pin)
    {
        var target = pin.Normalize() ?? throw new InvalidOperationException("The item is invalid.");
        if (target.Kind == DockPinKind.Website && target.Browser is { } browser && File.Exists(browser))
        {
            var selected = new ProcessStartInfo(browser) { UseShellExecute = false };
            selected.ArgumentList.Add(target.Target);
            using var opened = Process.Start(selected);
            return;
        }
        if ((target.Kind == DockPinKind.Folder && !Directory.Exists(target.Target)) ||
            (target.Kind == DockPinKind.App && !File.Exists(target.Target)))
            throw new FileNotFoundException("The item has moved or is unavailable.");
        var start = new ProcessStartInfo(target.Target) { UseShellExecute = true };
        if (target.Kind == DockPinKind.App && Path.GetExtension(target.Target).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            start.WorkingDirectory = Path.GetDirectoryName(target.Target)!;
        using var process = Process.Start(start);
    }
}
