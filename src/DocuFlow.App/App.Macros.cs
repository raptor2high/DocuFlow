using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private MacroProvider _macroProvider = null!;
    private readonly Dictionary<Guid, IShortcut> _macroHotkeys = [];
    private bool _macroSelectionPending;
    private readonly HashSet<Guid> _runningMacros = [];

    public IReadOnlyList<MacroStepOption> MacroOptions => ShortcutMacro.IsAvailable ? _macroProvider.Options : [];

    public string? MacroStatus(ShortcutMacro macro)
    {
        if (!ShortcutMacro.IsAvailable) return "Planned";
        if (!_macroProvider.Supports(macro)) return "A step is unavailable. Edit to replace it.";
        if (!macro.Enabled) return "Off";
        return _macroHotkeys.ContainsKey(macro.Id) ? null : "Keys unavailable. Edit or retry.";
    }

    public string? SaveMacro(ShortcutMacro macro)
    {
        if (!ShortcutMacro.IsAvailable) return "Custom shortcuts and macros are planned.";
        if (string.IsNullOrWhiteSpace(macro.Name)) return "Give the shortcut a name.";
        if (ShortcutMacro.NormalizeShortcut(macro.Shortcut) is not { } combo)
            return "Choose a keyboard shortcut.";
        if (macro.StepIds.Length == 0) return "Add at least one step.";
        if (!_macroProvider.Supports(macro) && macro.Enabled) return "Replace any unavailable steps before turning this shortcut on.";
        if (combo == _settings.WheelShortcut)
            return $"{KeyCombo.Display(combo)} is assigned to the wheel.";
        if (_settings.ShortcutMacros.Any(other => other.Id != macro.Id && other.Shortcut == combo))
            return $"{KeyCombo.Display(combo)} is assigned to another shortcut.";

        var saved = macro with { Name = macro.Name.Trim(), Shortcut = combo, StepIds = [.. macro.StepIds] };
        if (saved.Enabled && !TryClaimMacro(saved))
            return $"{KeyCombo.Display(combo)} is unavailable. Choose different keys.";
        if (!saved.Enabled) ReleaseMacro(saved.Id);

        bool exists = _settings.ShortcutMacros.Any(other => other.Id == saved.Id);
        _settings.ShortcutMacros = exists
            ? _settings.ShortcutMacros.Select(other => other.Id == saved.Id ? saved : other).ToArray()
            : [.. _settings.ShortcutMacros, saved];
        ScheduleSave();
        return null;
    }

    public void DeleteMacro(Guid id)
    {
        if (!ShortcutMacro.IsAvailable) return;
        ReleaseMacro(id);
        _settings.ShortcutMacros = _settings.ShortcutMacros.Where(macro => macro.Id != id).ToArray();
        ScheduleSave();
    }

    private void RegisterSavedMacros()
    {
        if (!ShortcutMacro.IsAvailable || InputsSuspended) return;
        foreach (var macro in _settings.ShortcutMacros)
            if (macro.Enabled && _macroProvider.Supports(macro) && macro.Shortcut != _settings.WheelShortcut)
                TryClaimMacro(macro);
    }

    private bool TryClaimMacro(ShortcutMacro macro)
    {
        if (_messages is null || !KeyCombo.TryParse(macro.Shortcut, out uint modifiers, out uint key)) return false;
        if (_macroHotkeys.TryGetValue(macro.Id, out var current) && current.Modifiers == modifiers && current.Key == key)
            return true;

        var replacement = Shortcuts.Claim(_messages, modifiers, key, () => OnMacroShortcut(macro.Id, macro.Shortcut), AutomaticInputAllowed);
        if (!replacement.Registered) { replacement.Dispose(); return false; }
        ReleaseMacro(macro.Id);
        _macroHotkeys[macro.Id] = replacement;
        return true;
    }

    private void ReleaseMacro(Guid id)
    {
        if (_macroHotkeys.Remove(id, out var hotkey)) hotkey.Dispose();
    }

    private void ReleaseMacros()
    {
        foreach (var hotkey in _macroHotkeys.Values) hotkey.Dispose();
        _macroHotkeys.Clear();
    }

    private async void OnMacroShortcut(Guid id, string combo)
    {
        if (!ShortcutMacro.IsAvailable || !AutomaticInputAllowed()) return;
        if (_settingsWindow?.CaptureMacroKey(combo) == true) return;
        if (Paused || _jobs is null || _macroSelectionPending || _runningMacros.Contains(id) ||
            _interaction?.IsActive == true || !ExplorerSelection.CanReadMacroSelection) return;
        var macro = _settings.ShortcutMacros.FirstOrDefault(item => item.Id == id && item.Enabled && item.Shortcut == combo);
        if (macro is null) return;

        try
        {
            IReadOnlyList<string>? selection;
            _macroSelectionPending = true;
            try { selection = await ExplorerSelection.FromFocusedFileListAsync(); }
            finally { _macroSelectionPending = false; }
            if (selection is null || !AutomaticInputAllowed() || _interaction?.IsActive == true || !_settings.ShortcutMacros.Contains(macro)) return;
            if (selection.Count == 0)
            {
                _toasts.ShowMessage(ToastKind.Info, macro.Name, "Select the files to use in File Explorer, then press the shortcut.",
                    ScreenInfo.CursorPosition);
                return;
            }

            var files = new FileSet(selection);
            Log.Info($"Macro {macro.Id:N}: queued for {files.Count} selected file(s)");
            var job = _jobs.Enqueue(_macroProvider.Describe(macro), files, CreateContext() with { Input = macro });
            _runningMacros.Add(id);
            _toasts.ShowJob(job, ScreenInfo.CursorPosition, _shell.Reveal, _settings.OfferUndo ? _shell.Recycle : null);
            await job.Completion;
            var outputs = job.Outcomes.Where(outcome => outcome.Output is not null).Select(outcome => outcome.Output!).ToList();
            if (outputs.Count > 0)
            {
                if (_settings.RevealWhenDone) _shell.Reveal(outputs);
                OnSuccessfulJob();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not run shortcut", ex);
            _toasts.ShowMessage(ToastKind.Error, macro.Name, "DocuFlow couldn't run this shortcut.", ScreenInfo.CursorPosition);
        }
        finally { _runningMacros.Remove(id); }
    }
}
