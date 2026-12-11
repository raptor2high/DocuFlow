using System.ComponentModel;
using System.Runtime.InteropServices;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Launchers;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _scenesHotkey;
    private DockRadialWindow? _scenesPicker;
    private CancellationTokenSource? _sceneRun;

    public bool ScenesShortcutAvailable => !Paused && _scenesHotkey?.Registered == true;
    public bool SceneIsRunning => _sceneRun is not null;

    public void RetryScenesShortcut() => TryApplyScenesShortcut(_settings.ScenesShortcut);

    public bool TrySetScenesShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (ScenesHaveShortcut && ScenesKeyConflicts(normalized)) return false;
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

    private bool ScenesKeyConflicts(string combo) =>
        (_settings.KeyboardShortcut && combo == _settings.WheelShortcut) ||
        (DockHasShortcut && combo == _settings.DockShortcut) ||
        (MediaHasShortcut && combo == _settings.MediaWheelShortcut) ||
        (QuickTogglesHaveShortcut && combo == _settings.QuickTogglesShortcut) ||
        (ClipboardHasShortcut && combo == _settings.ClipboardWheelShortcut) ||
        (RecentFilesHaveShortcut && combo == _settings.RecentFilesShortcut) ||
        (JustDeletedHasShortcut && combo == _settings.JustDeletedShortcut) ||
        (JustClosedHasShortcut && combo == _settings.JustClosedShortcut) ||
        (TextWheelHasShortcut && combo == _settings.TextWheelShortcut) ||
        (_settings.InputLockShortcutEnabled && combo == _settings.InputLockShortcut) ||
        (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == combo));

    private bool TryApplyScenesShortcut(string combo) => TryApplyLauncherShortcut(ref _scenesHotkey, combo, ScenesHaveShortcut, OnScenesShortcut);

    public string? SaveScenesSetup(WorkspaceScene[] scenes, bool changeKey, string? shortcut)
    {
        var staged = _settings.Clone();
        staged.Scenes = scenes;
        if (changeKey)
        {
            if (shortcut is not null && !KeyCombo.TryParseWheelShortcut(shortcut, out _, out _))
                return "Choose a valid Scenes shortcut.";
            staged.ScenesShortcutEnabled = shortcut is not null;
            if (shortcut is not null) staged.ScenesShortcut = shortcut;
        }
        staged.Normalize();
        if (staged.Scenes.Length != scenes.Length) return "Give each scene a unique name and at least one action.";

        if (changeKey && shortcut is not null &&
            (ScenesKeyConflicts(staged.ScenesShortcut) ||
             !TryApplyLauncherShortcut(ref _scenesHotkey, staged.ScenesShortcut, true, OnScenesShortcut)))
            return "That shortcut is unavailable. Pick another or keep the key off.";

        try { _store.Save(staged); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RetryScenesShortcut();
            Log.Error("Could not save Scenes", ex);
            return "DocuFlow couldn’t save your scenes. Try again.";
        }

        bool keyChanged = _settings.ScenesShortcut != staged.ScenesShortcut ||
            _settings.ScenesShortcutEnabled != staged.ScenesShortcutEnabled || (_settings.Scenes.Length == 0) != (staged.Scenes.Length == 0);
        _settings.Scenes = staged.Scenes;
        _settings.ScenesShortcut = staged.ScenesShortcut;
        _settings.ScenesShortcutEnabled = staged.ScenesShortcutEnabled;
        CloseScenesPicker();
        if (keyChanged)
        {
            RetryScenesShortcut();
            RetryDockShortcut();
            RetryMediaWheelShortcut();
            RetryQuickTogglesShortcut();
            RetryClipboardWheelShortcut();
            RetryRecentFilesShortcut();
            RetryJustDeletedShortcut();
            RetryJustClosedShortcut();
            RetryTextWheelShortcut();
            RetryInputLockShortcut();
        }
        else if (changeKey && staged.Scenes.Length == 0)
            RetryScenesShortcut(); // A key chosen before setup is saved without reserving it.
        return null;
    }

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
        var picker = new DockRadialWindow(_settings.Scenes, _settings.WheelSize, RunScene);
        _scenesPicker = picker;
        picker.Closed += (_, _) => _scenesPicker = null;
        picker.ShowAt(ScreenInfo.CursorPosition);
    }

    private void CloseScenesPicker() => _scenesPicker?.Dismiss();

    public void RunScene(Guid id)
    {
        if (Paused || SceneIsRunning || _settings.Scenes.FirstOrDefault(scene => scene.Id == id) is not { } scene) return;
        _ = RunSceneItemsAsync(scene, scene.Items, scene.CloseApps, scene.BestPerformance, scene.OpenGameBar);
    }

    private async Task RunSceneItemsAsync(WorkspaceScene scene, IReadOnlyList<DockPin> items,
        IReadOnlyList<DockPin> closeApps, bool bestPerformance, bool gameBar)
    {
        if (Paused || SceneIsRunning) return;
        CloseScenesPicker();
        CloseDock();
        using var run = new CancellationTokenSource();
        _sceneRun = run;
        _settingsVm?.RefreshScenesShortcut();
        var anchor = ScreenInfo.CursorPosition;
        var toast = _settings.ShowCompletionNotifications ? _toasts.ShowProgress(anchor) : null;
        if (toast is not null)
        {
            toast.CancelRequested += run.Cancel;
            toast.SetRunning($"Setting up {scene.Name}…",
                string.Join(" · ", new[] { closeApps.Count > 0 ? $"Closes {closeApps.Count} apps" : null,
                    bestPerformance ? "Best performance" : null, items.Count > 0 ? $"Opens {items.Count} items" : null,
                    gameBar ? "Xbox Game Bar" : null }.OfType<string>()), 0, indeterminate: true);
        }
        var failed = new List<DockPin>();
        var problems = new List<string>();
        bool retryPower = bestPerformance, retryGameBar = gameBar;
        int index = 0;
        try
        {
            IReadOnlyList<string> stillOpen = [];
            if (closeApps.Count > 0)
            {
                stillOpen = await Task.Run(() => ForegroundApps.CloseAppWindowsAsync(
                    closeApps.Select(SceneAppIdentity).ToArray(), run.Token));
                foreach (var app in closeApps.Where(app => stillOpen.Contains(SceneAppIdentity(app), StringComparer.OrdinalIgnoreCase)))
                    problems.Add($"{app.Name} still has an open window. Check it for a save prompt.");
            }
            run.Token.ThrowIfCancellationRequested();
            if (bestPerformance)
            {
                retryPower = !await Task.Run(SetScenePerformance);
                if (retryPower) problems.Add("Windows couldn’t switch to Best performance.");
            }
            for (; index < items.Count; index++)
            {
                run.Token.ThrowIfCancellationRequested();
                var pin = items[index];
                if (pin.Kind == DockPinKind.App && stillOpen.Contains(SceneAppIdentity(pin), StringComparer.OrdinalIgnoreCase))
                {
                    failed.Add(pin);
                    continue;
                }
                try
                {
                    if (pin.Kind == DockPinKind.App && pin.Target.StartsWith(DockPin.AppFolder, StringComparison.OrdinalIgnoreCase))
                        OpenDockAppId(pin);
                    else
                        await Task.Run(() => OpenLaunchItem(pin));
                }
                catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or
                    UnauthorizedAccessException or COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
                {
                    Log.Warn($"Scene item failed ({ex.GetType().Name})");
                    failed.Add(pin);
                }
            }
            run.Token.ThrowIfCancellationRequested();
            if (gameBar)
            {
                retryGameBar = !await OpenSceneGameBarAsync();
                if (retryGameBar) problems.Add("Xbox Game Bar is unavailable.");
            }
            if (failed.Count > 0) problems.Add($"Couldn’t open {string.Join(", ", failed.Select(item => item.Name))}.");

            if (problems.Count == 0)
                toast?.SetResult(ToastKind.Success, $"{scene.Name} is ready", items.Count == 0 ? "Scene actions finished." : $"Opened {items.Count} items.",
                    canShow: false, TimeSpan.FromSeconds(4));
            else
                ReportIssues(ToastKind.Warning, $"{scene.Name} needs attention", string.Join(" ", problems), failed);
        }
        catch (OperationCanceledException) when (run.IsCancellationRequested)
        {
            ReportIssues(ToastKind.Info, $"{scene.Name} stopped", "Completed actions were kept.", [.. failed, .. items.Skip(index)]);
        }
        finally
        {
            _sceneRun = null;
            _settingsVm?.RefreshScenesShortcut();
        }

        void ReportIssues(ToastKind kind, string title, string detail, IReadOnlyList<DockPin> remaining)
        {
            if (Dispatcher.HasShutdownStarted) return;
            if (remaining.Count == 0 && !retryPower && !retryGameBar)
            {
                if (toast is not null) toast.SetResult(kind, title, detail, canShow: false, TimeSpan.FromSeconds(10));
                else if (kind != ToastKind.Info) _toasts.ShowMessage(kind, title, detail, anchor, TimeSpan.FromSeconds(10));
                return;
            }
            toast?.FadeOutAndClose();
            _toasts.ShowAction(kind, title, detail, "Retry remaining actions", () =>
            {
                if (Paused || SceneIsRunning || !_settings.Scenes.Any(saved => saved.HasSameItems(scene)))
                {
                    OpenSettings("Scenes");
                    return;
                }
                _ = RunSceneItemsAsync(scene, remaining, [], retryPower, retryGameBar);
            }, anchor);
        }
    }

    private static string SceneAppIdentity(DockPin pin) => pin.Target.StartsWith(DockPin.AppFolder, StringComparison.OrdinalIgnoreCase)
        ? pin.Target[DockPin.AppFolder.Length..] : pin.Target;

    private static bool SetScenePerformance()
    {
        var best = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
        try
        {
            if (PowerGetUserConfiguredACPowerMode(out var oldAc) == 0 && PowerGetUserConfiguredDCPowerMode(out _) == 0 &&
                PowerSetUserConfiguredACPowerMode(in best) == 0)
            {
                if (PowerSetUserConfiguredDCPowerMode(in best) == 0) return true;
                PowerSetUserConfiguredACPowerMode(in oldAc);
            }
        }
        catch (EntryPointNotFoundException) { } // Older Windows installations only expose power plans.
        var highPerformance = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        return PowerSetActiveScheme(IntPtr.Zero, in highPerformance) == 0;
    }

    private static async Task<bool> OpenSceneGameBarAsync()
    {
        try
        {
            foreach (var address in new[] { "ms-gamebar:", "ms-gamingoverlay:" })
            {
                var uri = new Uri(address);
                if (await global::Windows.System.Launcher.QueryUriSupportAsync(uri, global::Windows.System.LaunchQuerySupportType.Uri) ==
                    global::Windows.System.LaunchQuerySupportStatus.Available &&
                    await global::Windows.System.Launcher.LaunchUriAsync(uri))
                    return true;
            }
            return false;
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warn($"Game Bar activation failed ({ex.GetType().Name})");
            return false;
        }
    }

    [DllImport("powrprof.dll")] private static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerGetUserConfiguredDCPowerMode(out Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerSetUserConfiguredACPowerMode(in Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerSetUserConfiguredDCPowerMode(in Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr user, in Guid scheme);
}
