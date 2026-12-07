using System.Windows;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Settings;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _inputLockHotkey;
    private InputLock? _inputLock;
    private InputLockBanner? _inputLockBanner;
    public bool InputLockShortcutAvailable => !Paused && _inputLockHotkey?.Registered == true;
    public bool InputLockActive => _inputLock is not null;

    public void RetryInputLockShortcut()
    {
        TryApplyLauncherShortcut(ref _inputLockHotkey, _settings.InputLockShortcut, _settings.InputLockShortcutEnabled, OnInputLockKey);
        _settingsVm?.RefreshInputLockShortcut();
    }

    public bool TrySetInputLockShortcut(string combo)
    {
        if (InputLockActive || !KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyLauncherShortcut(ref _inputLockHotkey, normalized, _settings.InputLockShortcutEnabled, OnInputLockKey)) return false;
        _settings.InputLockShortcut = normalized;
        ScheduleSave();
        return true;
    }

    private void OnInputLockKey()
    {
        if (_settingsWindow?.CaptureMacroKey(_settings.InputLockShortcut) == true ||
            _settingsWindow?.HandleRegisteredShortcut(_settings.InputLockShortcut) == true) return;
        BeginInputLock(trial: false);
    }

    public void TryInputLock() => BeginInputLock(trial: true);

    private void BeginInputLock(bool trial)
    {
        if (InputLockActive || !_settings.InputLockShortcutEnabled || !InputLockShortcutAvailable ||
            _inputLockHotkey is not { } shortcut) return;

        IntPtr foreground = VsCodeSelection.ForegroundWindow;
        var anchor = Win32.GetWindowRect(foreground, out var bounds)
            ? new Win32.POINT(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2)
            : ScreenInfo.CursorPosition;
        if (_readingSelection || _copyingSelection || _textDialogOpen || _interaction?.IsActive == true || _detector?.IsArmed == true)
        {
            _toasts?.ShowMessage(ToastKind.Info, "Finish what you’re doing first", "Try Input lock again once your current action is done.", anchor);
            return;
        }

        bool lockMouse = _settings.InputLockMouse;
        var banner = new InputLockBanner(KeyCombo.Display(_settings.InputLockShortcut), lockMouse, trial);
        InputLock? session = null;
        session = new InputLock(shortcut.Modifiers, shortcut.Key, lockMouse, trial ? TimeSpan.FromSeconds(15) : null,
            () => Dispatcher.BeginInvoke(() => { if (_inputLock == session) EndInputLock(); }));
        if (!session.Start())
        {
            banner.Close();
            _toasts?.ShowMessage(ToastKind.Warning, "Couldn’t lock input", "Windows kept your input active. Try again from your desktop.", anchor);
            return;
        }

        _inputLock = session;
        DismissSnippet();
        _inputLockBanner = banner;
        banner.Closed += (_, _) => { if (_inputLock == session) EndInputLock(closeBanner: false); };
        try
        {
            banner.ShowAt(anchor);
            _settingsVm?.RefreshInputLockShortcut();
        }
        catch
        {
            EndInputLock();
            throw;
        }
    }

    private void EndInputLock(bool closeBanner = true)
    {
        var banner = _inputLockBanner;
        var session = _inputLock;
        _inputLockBanner = null;
        _inputLock = null;
        session?.Dispose();
        if (closeBanner) banner?.Close();
        if (session is not null) _settingsVm?.RefreshInputLockShortcut();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        EndInputLock();
        base.OnSessionEnding(e);
    }
}
