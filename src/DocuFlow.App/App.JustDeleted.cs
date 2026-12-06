using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using DocuFlow.Conversion;
using DocuFlow.Infrastructure;
using DocuFlow.UI.JustDeleted;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Shell;
using Microsoft.CSharp.RuntimeBinder;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _justDeletedHotkey;
    private JustDeletedWheel? _justDeletedWheel;
    private bool _restoreDeletedInProgress;

    private bool JustDeletedHasShortcut => _settings.JustDeletedShortcutEnabled;
    public bool JustDeletedShortcutAvailable => !Paused && _justDeletedHotkey?.Registered == true;

    public void RetryJustDeletedShortcut() => TryApplyJustDeletedShortcut(_settings.JustDeletedShortcut);

    public bool TrySetJustDeletedShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (JustDeletedHasShortcut &&
            ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
             (DockHasShortcut && normalized == _settings.DockShortcut) ||
             (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
             (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
             (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
             (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
             (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
             (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
             (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyJustDeletedShortcut(normalized)) return false;
        _settings.JustDeletedShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool TryApplyJustDeletedShortcut(string combo) =>
        TryApplyLauncherShortcut(ref _justDeletedHotkey, combo, JustDeletedHasShortcut, OnJustDeletedShortcut);

    private void OnJustDeletedShortcut()
    {
        if (!AutomaticInputAllowed()) return;
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.JustDeletedShortcut) == true) return;
        if (!JustDeletedShortcutAvailable || !JustDeletedHasShortcut || _readingSelection || _interaction?.IsActive == true) return;
        OpenJustDeleted();
    }

    public void OpenJustDeleted()
    {
        if (_justDeletedWheel is not null) { CloseJustDeleted(); return; }
        if (Paused) return;
        CloseDock();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustClosed();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        var wheel = new JustDeletedWheel(ReadJustDeletedAsync, RestoreDeletedAsync, OpenRecycleBin, _settings.WheelSize);
        _justDeletedWheel = wheel;
        wheel.Closed += (_, _) => _justDeletedWheel = null;
        wheel.ShowAt(ScreenInfo.CursorPosition);
    }

    private static async Task<IReadOnlyList<RecycledItem>> ReadJustDeletedAsync(CancellationToken token)
    {
        IReadOnlyList<RecycledItem> items = [];
        try { await StaWorker.RunAsync(() => items = RecycleBinHistory.Read(token), "DocuFlow Recycle Bin"); }
        catch (RuntimeBinderException ex) { throw new InvalidOperationException("Windows could not read the Recycle Bin.", ex); }
        return items;
    }

    private async Task<RecycleRestore> RestoreDeletedAsync(RecycledItem item, CancellationToken token)
    {
        if (Paused || _restoreDeletedInProgress) return RecycleRestore.Unavailable;
        _restoreDeletedInProgress = true;
        try
        {
            var anchor = ScreenInfo.CursorPosition;
            var result = RecycleRestore.Unavailable;
            await StaWorker.RunAsync(() => result = RecycleBinHistory.Restore(item, token), "DocuFlow restore deleted item");
            if (result == RecycleRestore.Restored && _settings.ShowCompletionNotifications)
            {
                string folder = Path.GetFileName(item.OriginalFolder);
                _toasts?.ShowMessage(ToastKind.Success, $"{item.Name} is back",
                    folder.Length == 0 ? $"Restored to {item.OriginalFolder}" : $"Restored to {folder}", anchor);
            }
            return result;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidOperationException or RuntimeBinderException)
        {
            Log.Warn($"Could not restore a Recycle Bin item ({ex.GetType().Name})");
            return RecycleRestore.Unavailable;
        }
        finally { _restoreDeletedInProgress = false; }
    }

    private static bool OpenRecycleBin()
    {
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            { UseShellExecute = true };
            start.ArgumentList.Add("shell:RecycleBinFolder");
            using var process = Process.Start(start);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { return false; }
    }

    private void CloseJustDeleted() => _justDeletedWheel?.Dismiss();

    private void ReleaseJustDeletedShortcut()
    {
        _justDeletedHotkey?.Dispose();
        _justDeletedHotkey = null;
    }
}
