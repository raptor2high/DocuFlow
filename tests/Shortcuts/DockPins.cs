#:project ../../src/DocuFlow.Infrastructure/DocuFlow.Infrastructure.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true

using DocuFlow.Infrastructure;

static DockPin Pin(DockPinKind kind, string target) => new(Guid.NewGuid(), kind, "Test pin", target);

var site = Pin(DockPinKind.Website, " HTTPS://example.invalid/docs?q=1 ").Normalize();
Check(site?.Target == "https://example.invalid/docs?q=1", "A website keeps its path and query");
Check(site?.SameTarget(Pin(DockPinKind.Website, "https://example.invalid/Docs?q=1")) == false, "URL paths are case-sensitive");
foreach (string target in new[] { "file:///C:/test.txt", "javascript:alert(1)", "https://user:password@example.invalid", "ftp://example.invalid" })
    Check(Pin(DockPinKind.Website, target).Normalize() is null, $"Unsupported website address: {target}");
Check(Pin(DockPinKind.App, @"C:\Apps\demo.exe").Normalize() is not null, "Executable pin");
Check(Pin(DockPinKind.App, @"C:\Apps\demo.lnk").Normalize() is not null, "Windows shortcut pin");
Check(Pin(DockPinKind.App, @"C:\Apps\demo.bat").Normalize() is null, "Script path is not an app pin");
Check(Pin(DockPinKind.App, "demo.exe").Normalize() is null, "Relative app paths are rejected");
Check(Pin(DockPinKind.App, DockPin.AppFolder + "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App").Normalize() is not null, "Installed Windows app pin");
Check(Pin(DockPinKind.App, DockPin.AppFolder + "..\\unexpected.exe").Normalize() is null, "Malformed installed-app identifier is rejected");
Check(Pin(DockPinKind.Folder, @"C:\Documents\Folder").SameTarget(Pin(DockPinKind.Folder, @"c:\documents\folder")), "Folder duplicate comparison");
Check(Pin(DockPinKind.Folder, @"C:\Documents\Folder\").Normalize()?.Target == @"C:\Documents\Folder", "Folder paths with a trailing separator normalize");

string path = Path.Combine(Path.GetTempPath(), $"docuflow-dock-{Guid.NewGuid():N}.json");
var store = new SettingsStore(path);
try
{
    Check(store.Load().DockPins.Length == 0 && store.Load().DockShortcut == KeyCombo.DefaultDock, "Default empty Dock profile");
    File.WriteAllText(path, """{"dockPins": null, "dockShortcut": "Ctrl+C"}""");
    Check(store.Load().DockPins.Length == 0 && store.Load().DockShortcut == KeyCombo.DefaultDock, "Invalid settings recover safely");
    var group = new DockPin(Guid.NewGuid(), DockPinKind.Group, "Work", "") { Items = [site!] };
    Check(group.Normalize() == group && group.Normalize(allowGroup: false) is null, "Groups can only be used in Dock");
    Check((group with { Items = [group] }).Normalize() is null, "Nested groups are rejected");
    var pins = new[] { Pin(DockPinKind.Folder, @"C:\Documents"), site!, group };
    store.Save(new AppSettings { DockPins = pins, DockShortcut = "alt+ctrl+m", DockShortcutEnabled = false });
    var saved = store.Load();
    Check(saved.DockPins[..2].SequenceEqual(pins[..2]) && saved.DockPins[2].Items!.SequenceEqual(group.Items!) &&
        saved.DockShortcut == "Ctrl+Alt+M" && !saved.DockShortcutEnabled, "Pins, group items, order, keys and Off state are saved");
}
finally
{
    File.Delete(path);
    File.Delete(path + ".tmp");
}

Console.WriteLine("Dock pin validation and settings persistence passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
}
