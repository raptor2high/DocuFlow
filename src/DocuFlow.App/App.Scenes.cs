using System.ComponentModel;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Launchers;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _scenesHotkey;
    private DockWindow? _scenesPicker;
    private CancellationTokenSource? _sceneRun;

    public bool ScenesShortcutAvailable => !Paused && _scenesHotkey?.Registered == true;
    public bool SceneIsRunning => _sceneRun is not null;

    public void RetryScenesShortcut() => TryApplyScenesShortcut(_settings.ScenesShortcut);

    public bool TrySetScenesShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (ScenesHaveShortcut &&
            ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
             (DockHasShortcut && normalized == _settings.DockShortcut) ||
             (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
             (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
             (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
             (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
             (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
             (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
             (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyScenesShortcut(normalized)) return false;
        _settings.ScenesShortcut = normalized;
        RetryDockShortcut();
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

    private bool ScenesHaveShortcut => _settings.ScenesShortcutEnabled && _settings.Scenes.Length > 0;

    private bool TryApplyScenesShortcut(string combo) => TryApplyLauncherShortcut(ref _scenesHotkey, combo, ScenesHaveShortcut, OnScenesShortcut);

    private void OnScenesShortcut()
    {
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.ScenesShortcut) == true) return;
        if (!ScenesShortcutAvailable || !_settings.ScenesShortcutEnabled || _readingSelection || _interaction?.IsActive == true) return;
        OpenScenesPicker();
    }

    public void OpenScenesPicker()
    {
        if (_scenesPicker is not null) { CloseScenesPicker(); return; }
        if (Paused || SceneIsRunning || _settings.Scenes.Length == 0) return;
        CloseDock();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        _interaction?.CloseWheelOnPause();
        var choices = _settings.Scenes.Select(scene => new LaunchChoice(scene.Name, "\uE7FC", DescribeSceneItems(scene), () => RunScene(scene.Id)));
        var picker = new DockWindow("Scenes", "Manage scenes", choices, () => OpenSettings("Scenes"));
        _scenesPicker = picker;
        picker.Closed += (_, _) => _scenesPicker = null;
        picker.ShowAt(ScreenInfo.CursorPosition);
    }

    private static string DescribeSceneItems(WorkspaceScene scene) => string.Join(", ", scene.Items.Select(item => item.Name));

    private void CloseScenesPicker() => _scenesPicker?.Dismiss();

    public void RunScene(Guid id)
    {
        if (Paused || SceneIsRunning || _settings.Scenes.FirstOrDefault(scene => scene.Id == id) is not { } scene) return;
        _ = RunSceneItemsAsync(scene, scene.Items);
    }

    private async Task RunSceneItemsAsync(WorkspaceScene scene, IReadOnlyList<DockPin> items)
    {
        if (Paused || SceneIsRunning) return;
        CloseScenesPicker();
        CloseDock();
        using var run = new CancellationTokenSource();
        _sceneRun = run;
        _settingsVm?.RefreshScenesShortcut();
        var failed = new List<DockPin>();
        int opened = 0;
        try
        {
            await Task.Run(() =>
            {
                foreach (var item in items)
                {
                    if (run.IsCancellationRequested) break;
                    try { OpenLaunchItem(item); opened++; }
                    catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
                    {
                        Log.Warn($"Scene item failed ({ex.GetType().Name})");
                        failed.Add(item);
                    }
                }
            });

            if (Dispatcher.HasShutdownStarted) return;
            var anchor = ScreenInfo.CursorPosition;
            if (run.IsCancellationRequested)
            {
                DockPin[] remaining = [.. failed, .. items.Skip(opened + failed.Count)];
                if (remaining.Length > 0 && _settings.Scenes.Any(saved => saved.HasSameItems(scene)))
                    ShowSceneRetry(scene, remaining, $"{scene.Name}: {opened} of {items.Count} opened",
                        "The scene stopped when DocuFlow paused.", "Open remaining items", ToastKind.Info);
                return;
            }
            if (failed.Count == 0)
            {
                if (_settings.ShowCompletionNotifications)
                    _toasts.ShowMessage(ToastKind.Success, $"{scene.Name} opened", $"Opened {opened} of {items.Count} items.", anchor);
                return;
            }

            string failedNames = string.Join(", ", failed.Take(2).Select(item => item.Name));
            if (failed.Count > 2) failedNames += $" and {failed.Count - 2} more";
            ShowSceneRetry(scene, failed, $"{scene.Name}: {opened} of {items.Count} opened",
                $"Couldn’t open {failedNames}.", "Retry failed items", ToastKind.Error);
        }
        finally
        {
            _sceneRun = null;
            _settingsVm?.RefreshScenesShortcut();
        }
    }

    private void ShowSceneRetry(WorkspaceScene scene, IReadOnlyList<DockPin> items, string title, string detail, string label, ToastKind kind)
    {
        _toasts.ShowAction(kind, title, detail, label, () =>
        {
            if (Paused || SceneIsRunning)
            {
                ShowSceneRetry(scene, items, title, Paused ? "Resume DocuFlow to continue." : "Wait for the current scene to finish.", label, kind);
                return;
            }
            if (_settings.Scenes.Any(saved => saved.HasSameItems(scene)))
                _ = RunSceneItemsAsync(scene, items);
            else OpenSettings("Scenes");
        }, ScreenInfo.CursorPosition);
    }
}
