using DocuFlow.Infrastructure;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private delegate ref IShortcut? ShortcutSlot();

    private sealed record ShortcutBinding(string Default, Func<string> Read, Action<string> Save,
        ShortcutSlot GetSlot, Func<string, bool> Apply);

    public IReadOnlySet<string> ResetShortcutCycles(IReadOnlyList<string> pendingDefaults)
    {
        ShortcutBinding[] bindings =
        [
            new(KeyCombo.DefaultWheel, () => _settings.WheelShortcut, key => _settings.WheelShortcut = key,
                () => ref _hotkey, key => TryApplyHotkey(_settings.KeyboardShortcut, key)),
            new(KeyCombo.DefaultDock, () => _settings.DockShortcut, key => _settings.DockShortcut = key,
                () => ref _dockHotkey, TryApplyDockShortcut),
            new(KeyCombo.DefaultScenes, () => _settings.ScenesShortcut, key => _settings.ScenesShortcut = key,
                () => ref _scenesHotkey, TryApplyScenesShortcut),
            new(KeyCombo.DefaultMediaWheel, () => _settings.MediaWheelShortcut, key => _settings.MediaWheelShortcut = key,
                () => ref _mediaHotkey, TryApplyMediaWheelShortcut),
            new(KeyCombo.DefaultQuickToggles, () => _settings.QuickTogglesShortcut, key => _settings.QuickTogglesShortcut = key,
                () => ref _quickTogglesHotkey, TryApplyQuickTogglesShortcut),
            new(KeyCombo.DefaultClipboardWheel, () => _settings.ClipboardWheelShortcut, key => _settings.ClipboardWheelShortcut = key,
                () => ref _clipboardWheelHotkey, TryApplyClipboardWheelShortcut),
            new(KeyCombo.DefaultRecentFiles, () => _settings.RecentFilesShortcut, key => _settings.RecentFilesShortcut = key,
                () => ref _recentFilesHotkey, TryApplyRecentFilesShortcut),
            new(KeyCombo.DefaultJustDeleted, () => _settings.JustDeletedShortcut, key => _settings.JustDeletedShortcut = key,
                () => ref _justDeletedHotkey, TryApplyJustDeletedShortcut),
            new(KeyCombo.DefaultJustClosed, () => _settings.JustClosedShortcut, key => _settings.JustClosedShortcut = key,
                () => ref _justClosedHotkey, TryApplyJustClosedShortcut),
            new(KeyCombo.DefaultTextWheel, () => _settings.TextWheelShortcut, key => _settings.TextWheelShortcut = key,
                () => ref _textWheelHotkey, TryApplyTextWheelShortcut),
            new(KeyCombo.DefaultInputLock, () => _settings.InputLockShortcut, key => _settings.InputLockShortcut = key,
                () => ref _inputLockHotkey, key => TryApplyLauncherShortcut(ref _inputLockHotkey, key,
                    _settings.InputLockShortcutEnabled, OnInputLockKey)),
        ];

        var pending = bindings.Where(binding => pendingDefaults.Contains(binding.Default)).ToDictionary(binding => binding.Default);
        var reset = new HashSet<string>();
        while (pending.Count > 0)
        {
            string next = pending.Keys.First();
            var path = new List<ShortcutBinding>();
            while (pending.Remove(next, out var binding))
            {
                path.Add(binding);
                next = binding.Read();
            }
            int loopStart = path.FindIndex(binding => binding.Default == next);
            if (loopStart < 0 || loopStart == path.Count - 1) continue;
            var cycle = path.Skip(loopStart).ToArray();
            if (TryResetShortcutCycle(cycle)) reset.UnionWith(cycle.Select(binding => binding.Default));
        }
        if (reset.Count > 0) ScheduleSave();
        return reset;
    }

    private bool TryResetShortcutCycle(ShortcutBinding[] cycle)
    {
        if (InputLockActive && cycle.Any(binding => binding.Default == KeyCombo.DefaultInputLock)) return false;
        if (ShortcutMacro.IsAvailable && cycle.Any(binding => _settings.ShortcutMacros.Any(macro =>
                macro.Shortcut == binding.Default && (macro.Enabled || binding.Default == KeyCombo.DefaultWheel)))) return false;

        // A cycle already owns these combinations collectively. Release only its registrations, then claim them in their new order.
        string[] previous = cycle.Select(binding => binding.Read()).ToArray();
        foreach (var binding in cycle)
        {
            Release(binding);
            binding.Save(binding.Default);
        }
        if (cycle.All(binding => binding.Apply(binding.Default))) return true;

        // A different app can own a default, or claim one during the swap. Keep the entire cycle's saved assignments in that case.
        for (int i = 0; i < cycle.Length; i++)
        {
            Release(cycle[i]);
            cycle[i].Save(previous[i]);
        }
        for (int i = 0; i < cycle.Length; i++) cycle[i].Apply(previous[i]);
        return false;

        static void Release(ShortcutBinding binding)
        {
            ref var slot = ref binding.GetSlot();
            slot?.Dispose();
            slot = null;
        }
    }
}
