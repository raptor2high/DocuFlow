#:project ../../src/DocuFlow.Infrastructure/DocuFlow.Infrastructure.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true

using DocuFlow.Infrastructure;

string[] reserved = ["Ctrl+C", "Control+V", "shift + alt + c"];
string[] allowed = [KeyCombo.DefaultWheel, "Ctrl+Alt+C", "Ctrl+Shift+V", "Alt+C", "F16", "Mouse5"];
string settingsPath = Path.Combine(Path.GetTempPath(), $"docuflow-shortcuts-{Guid.NewGuid():N}.json");
var store = new SettingsStore(settingsPath);

try
{
    foreach (string shortcut in reserved)
    {
        Check(KeyCombo.TryParse(shortcut, out uint modifiers, out uint key), $"{shortcut} is a valid combination");
        Check(KeyCombo.WheelShortcutConflict(modifiers, key) is not null, $"{shortcut} has a reason shown in the picker");
        Check(!KeyCombo.TryParseWheelShortcut(shortcut, out _, out _), $"{shortcut} cannot be registered for the wheel");

        foreach (bool enabled in new[] { true, false })
        {
            store.Save(new AppSettings { WheelShortcut = shortcut, KeyboardShortcut = enabled, PasteAsFile = true });
            var settings = store.Load();
            Check(settings.WheelShortcut == KeyCombo.DefaultWheel, $"old {shortcut} settings fall back to the default");
            Check(settings.KeyboardShortcut == enabled && settings.PasteAsFile, "the saved On/Off choices are preserved");
        }
    }

    foreach (string shortcut in allowed)
    {
        Check(KeyCombo.TryParseWheelShortcut(shortcut, out _, out _), $"{shortcut} remains available");
        store.Save(new AppSettings { WheelShortcut = shortcut });
        Check(store.Load().WheelShortcut == KeyCombo.Normalize(shortcut), $"{shortcut} survives a settings reload");
    }

    Console.WriteLine("Wheel shortcut reservations and settings migration passed.");
}
finally
{
    File.Delete(settingsPath);
    File.Delete(settingsPath + ".tmp");
}

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
}
