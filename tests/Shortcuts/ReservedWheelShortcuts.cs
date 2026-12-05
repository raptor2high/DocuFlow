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

    File.WriteAllText(settingsPath, """{"wheelShortcut":"Ctrl+Alt+C"}""");
    var migrated = store.Load();
    Check(!migrated.MediaWheelShortcutEnabled && migrated.MediaWheelShortcut == KeyCombo.DefaultMediaWheel,
        "Older profiles get the Media wheel shortcut without claiming it by default");
    store.Save(new AppSettings { MediaWheelShortcutEnabled = true, MediaWheelShortcut = "alt + ctrl + F23" });
    var media = store.Load();
    Check(media.MediaWheelShortcutEnabled && media.MediaWheelShortcut == "Ctrl+Alt+F23", "The Media wheel remembers its shortcut and switch");
    store.Save(new AppSettings { MediaWheelShortcut = "Ctrl+C" });
    Check(store.Load().MediaWheelShortcut == KeyCombo.DefaultMediaWheel, "A reserved Media wheel shortcut restores its default");
    Check(!migrated.QuickTogglesShortcutEnabled && migrated.QuickTogglesShortcut == KeyCombo.DefaultQuickToggles,
        "Older profiles leave Quick toggles off with Ctrl+Alt+T available");
    store.Save(new AppSettings { QuickTogglesShortcutEnabled = true, QuickTogglesShortcut = "alt + ctrl + F22" });
    var quick = store.Load();
    Check(quick.QuickTogglesShortcutEnabled && quick.QuickTogglesShortcut == "Ctrl+Alt+F22", "Quick toggles remembers its shortcut and switch");
    store.Save(new AppSettings { QuickTogglesShortcut = "Ctrl+V" });
    Check(store.Load().QuickTogglesShortcut == KeyCombo.DefaultQuickToggles, "A reserved Quick toggles shortcut restores its default");
    Check(!migrated.ClipboardHistoryEnabled && !migrated.ClipboardWheelShortcutEnabled && migrated.ClipboardWheelShortcut == KeyCombo.DefaultClipboardWheel,
        "Older profiles leave clipboard history and its shortcut off");
    store.Save(new AppSettings { ClipboardHistoryEnabled = true, ClipboardWheelShortcut = "alt + ctrl + F21" });
    var clipboard = store.Load();
    Check(clipboard.ClipboardHistoryEnabled && !clipboard.ClipboardWheelShortcutEnabled && clipboard.ClipboardWheelShortcut == "Ctrl+Alt+F21",
        "History can be enabled independently of the Clipboard wheel shortcut");
    store.Save(new AppSettings { ClipboardWheelShortcut = "Ctrl+C" });
    Check(store.Load().ClipboardWheelShortcut == KeyCombo.DefaultClipboardWheel, "The Clipboard wheel cannot claim Copy");
    Check(!migrated.RecentFilesShortcutEnabled && migrated.RecentFilesShortcut == KeyCombo.DefaultRecentFiles,
        "Older profiles leave the Recent files shortcut off");
    store.Save(new AppSettings { RecentFilesShortcutEnabled = true, RecentFilesShortcut = "alt + ctrl + F20" });
    var recent = store.Load();
    Check(recent.RecentFilesShortcutEnabled && recent.RecentFilesShortcut == "Ctrl+Alt+F20", "Recent files remembers its shortcut and switch");
    store.Save(new AppSettings { RecentFilesShortcut = "Ctrl+V" });
    Check(store.Load().RecentFilesShortcut == KeyCombo.DefaultRecentFiles, "Recent files cannot claim Paste");
    Check(!migrated.JustDeletedShortcutEnabled && migrated.JustDeletedShortcut == KeyCombo.DefaultJustDeleted,
        "Older profiles leave the Just deleted shortcut off");
    store.Save(new AppSettings { JustDeletedShortcutEnabled = true, JustDeletedShortcut = "alt + ctrl + F19" });
    var deleted = store.Load();
    Check(deleted.JustDeletedShortcutEnabled && deleted.JustDeletedShortcut == "Ctrl+Alt+F19", "Just deleted remembers its shortcut and switch");
    store.Save(new AppSettings { JustDeletedShortcut = "Ctrl+C" });
    Check(store.Load().JustDeletedShortcut == KeyCombo.DefaultJustDeleted, "Just deleted cannot claim Copy");
    Check(!migrated.JustClosedShortcutEnabled && !migrated.JustClosedHistoryEnabled &&
        migrated.JustClosedShortcut == KeyCombo.DefaultJustClosed, "Older profiles leave Just closed history and shortcut off");
    store.Save(new AppSettings { JustClosedHistoryEnabled = true, JustClosedShortcut = "alt + ctrl + F18" });
    var closed = store.Load();
    Check(closed.JustClosedHistoryEnabled && !closed.JustClosedShortcutEnabled && closed.JustClosedShortcut == "Ctrl+Alt+F18",
        "Just closed history is independent of shortcut registration");
    store.Save(new AppSettings { JustClosedShortcut = "Ctrl+V" });
    Check(store.Load().JustClosedShortcut == KeyCombo.DefaultJustClosed, "Just closed cannot claim Paste");
    Check(!migrated.TextWheelShortcutEnabled && migrated.TextWheelShortcut == KeyCombo.DefaultTextWheel,
        "Older profiles leave the Text wheel shortcut off");
    store.Save(new AppSettings { TextWheelShortcutEnabled = true, TextWheelShortcut = "alt + ctrl + F17" });
    var textWheel = store.Load();
    Check(textWheel.TextWheelShortcutEnabled && textWheel.TextWheelShortcut == "Ctrl+Alt+F17", "Text wheel remembers its custom shortcut");
    store.Save(new AppSettings { TextWheelShortcut = "Ctrl+C" });
    Check(store.Load().TextWheelShortcut == KeyCombo.DefaultTextWheel, "Text wheel cannot claim Copy");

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
