namespace DocuFlow.Infrastructure;

public sealed record MacroStepOption(string Id, string Label);

/// <summary>A saved keyboard shortcut and its ordered file operations.</summary>
public sealed record ShortcutMacro(Guid Id, string Name, string Shortcut, string[] StepIds, bool Enabled = true)
{
    // Keep saved macros and the implementation available for future development.
    public static bool IsAvailable => false;

    public static string? NormalizeShortcut(string? text)
    {
        if (!KeyCombo.TryParse(text, out uint modifiers, out uint key) || KeyCombo.IsMouse(key))
            return null;
        bool hasCtrl = (modifiers & KeyCombo.Control) != 0;
        bool hasSecondModifier = (modifiers & (KeyCombo.Alt | KeyCombo.Shift)) != 0;
        return (hasCtrl && hasSecondModifier) || key is >= 0x7C and <= 0x87 ? KeyCombo.Format(modifiers, key) : null;
    }

    internal ShortcutMacro? Normalize()
    {
        string? shortcut = NormalizeShortcut(Shortcut);
        string? name = Name?.Trim();
        if (Id == Guid.Empty || string.IsNullOrEmpty(name) || shortcut is null ||
            StepIds is not { Length: > 0 } || StepIds.Any(string.IsNullOrWhiteSpace))
            return null;
        return this with { Name = name, Shortcut = shortcut };
    }
}
