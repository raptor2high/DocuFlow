using System.ComponentModel;
using System.Diagnostics;
using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.Jobs;
using DocuFlow.Tools;
using DocuFlow.UI.RecentFiles;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private readonly List<RecentFile> _recentOutputs = [];
    private IShortcut? _recentFilesHotkey;
    private RecentFilesWheel? _recentFilesWheel;

    private bool RecentFilesHaveShortcut => _settings.RecentFilesShortcutEnabled;
    public bool RecentFilesShortcutAvailable => !Paused && _recentFilesHotkey?.Registered == true;

    public void RetryRecentFilesShortcut() => TryApplyRecentFilesShortcut(_settings.RecentFilesShortcut);

    public bool TrySetRecentFilesShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (RecentFilesHaveShortcut &&
            ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
             (DockHasShortcut && normalized == _settings.DockShortcut) ||
             (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
             (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
             (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
             (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
             (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
             (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
             (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyRecentFilesShortcut(normalized)) return false;
        _settings.RecentFilesShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool TryApplyRecentFilesShortcut(string combo) =>
        TryApplyLauncherShortcut(ref _recentFilesHotkey, combo, RecentFilesHaveShortcut, OnRecentFilesShortcut);

    private void OnRecentFilesShortcut()
    {
        if (!AutomaticInputAllowed()) return;
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.RecentFilesShortcut) == true) return;
        if (!RecentFilesShortcutAvailable || !RecentFilesHaveShortcut || _readingSelection || _interaction?.IsActive == true) return;
        OpenRecentFiles();
    }

    public void OpenRecentFiles()
    {
        if (_recentFilesWheel is not null) { CloseRecentFiles(); return; }
        if (Paused) return;
        CloseDock();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        var wheel = new RecentFilesWheel(ReadRecentFilesAsync, OpenRecentFileAsync, _settings.WheelSize);
        _recentFilesWheel = wheel;
        wheel.Closed += (_, _) => _recentFilesWheel = null;
        wheel.ShowAt(ScreenInfo.CursorPosition);
    }

    private Task<IReadOnlyList<RecentFile>> ReadRecentFilesAsync(CancellationToken token)
    {
        var outputs = _recentOutputs.ToArray();
        return Task.Run(() =>
        {
            bool history = RecentFileCatalog.WindowsHistoryEnabled;
            string? recent = history ? Environment.GetFolderPath(Environment.SpecialFolder.Recent) : null;
            Environment.SpecialFolder[] savedLocations = [Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic];
            var saved = history ? savedLocations.Select(folder => Environment.GetFolderPath(folder)).Where(Path.IsPathFullyQualified).ToArray() : null;
            return RecentFileCatalog.Read(recent, KnownFolders.Downloads(), history ? outputs : [], token, saved);
        }, token);
    }

    private static async Task<RecentFileOpen> OpenRecentFileAsync(RecentFile file, CancellationToken token)
    {
        if (!await Task.Run(() => RecentFileCatalog.IsAvailable(file.Path), token)) return RecentFileOpen.Missing;
        token.ThrowIfCancellationRequested();
        try
        {
            if (file.OpenInExplorer)
                return ShellIntegration.RevealFile(file.Path) ? RecentFileOpen.Revealed : RecentFileOpen.Failed;
            using var process = Process.Start(new ProcessStartInfo(file.Path) { UseShellExecute = true, Verb = "open" });
            return RecentFileOpen.Opened;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 3) { return RecentFileOpen.Missing; }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.Warn($"Recent file could not be opened ({ex.GetType().Name})");
            return RecentFileOpen.Failed;
        }
    }

    private void OnRecentJobStarted(Job job)
    {
        job.Changed += CaptureOutput;
        void CaptureOutput(Job changed)
        {
            if (!changed.IsFinished) return;
            job.Changed -= CaptureOutput;
            var outputs = changed.Outcomes.Where(outcome => outcome.Status == OutcomeStatus.Succeeded)
                .Select(outcome => outcome.Output).OfType<string>().ToArray();
            if (outputs.Length == 0) return;
            if (Dispatcher.CheckAccess()) RememberRecentFiles(outputs);
            else Dispatcher.BeginInvoke(() => RememberRecentFiles(outputs));
        }
    }

    private void RememberRecentFiles(IEnumerable<string> paths)
    {
        if (Paused || !RecentFileCatalog.WindowsHistoryEnabled) return;
        DateTime time = DateTime.UtcNow;
        foreach (string path in paths.Where(Path.IsPathFullyQualified).TakeLast(64))
        {
            _recentOutputs.RemoveAll(file => file.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            _recentOutputs.Insert(0, new RecentFile(path, time, RecentFileSource.DocuFlow));
        }
        if (_recentOutputs.Count > 64) _recentOutputs.RemoveRange(64, _recentOutputs.Count - 64);
    }

    private void CloseRecentFiles() => _recentFilesWheel?.Dismiss();

    private void ReleaseRecentFilesShortcut()
    {
        _recentFilesHotkey?.Dispose();
        _recentFilesHotkey = null;
    }
}
