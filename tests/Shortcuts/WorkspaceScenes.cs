#:project ../../src/DocuFlow.Infrastructure/DocuFlow.Infrastructure.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true

using DocuFlow.Infrastructure;

var folder = new DockPin(Guid.NewGuid(), DockPinKind.Folder, "Source files", @"C:\Work");
var website = new DockPin(Guid.NewGuid(), DockPinKind.Website, "Reference", "https://example.invalid/");
var app = new DockPin(Guid.NewGuid(), DockPinKind.App, "Editor", @"C:\Apps\editor.exe");
var workspace = new WorkspaceScene(Guid.NewGuid(), "  Work  ", [folder, website, app, folder with { Id = Guid.NewGuid(), Target = @"c:\work\" }]);
var study = new WorkspaceScene(Guid.NewGuid(), "Study", [website, folder]);
var settings = new AppSettings
{
    ScenesShortcut = "alt+ctrl+f23",
    ScenesShortcutEnabled = false,
    Scenes = [workspace, workspace with { Name = "Duplicate ID" }, workspace with { Id = Guid.NewGuid(), Name = "WORK" }, study,
        new WorkspaceScene(Guid.NewGuid(), "Empty", []), new WorkspaceScene(Guid.Empty, "Invalid ID", [app])],
};
settings.Normalize();
Check(settings.Scenes.Select(scene => scene.Name).SequenceEqual(["Work", "Study"]), "Scene names, duplicates, and invalid scenes");
Check(settings.Scenes[0].Items.SequenceEqual([folder, website, app]), "Valid items retain their order and repeated targets appear once");
Check(settings.Scenes[0].HasSameItems(settings.Scenes[0] with { Items = [.. settings.Scenes[0].Items] }), "Reloaded items match the original scene");
Check(!settings.Scenes[0].HasSameItems(settings.Scenes[0] with { Items = [website, folder, app] }), "Edited items invalidate an earlier retry");
var configured = new WorkspaceScene(Guid.NewGuid(), "Gaming", [])
{
    Purpose = ScenePurpose.Gaming, BestPerformance = true, OpenGameBar = true,
    CloseApps = [app, folder, app with { Id = Guid.NewGuid() }, app with { Id = Guid.NewGuid(), Target = @"C:\Apps\editor.lnk" }],
};
var actions = configured.Normalize() ?? throw new InvalidOperationException("Scenes can perform actions without opening items.");
Check(actions.CloseApps.SequenceEqual([app]), "Close targets accept distinct app identities and reject folders and shortcuts");
Check(!actions.HasSameItems(actions with { BestPerformance = false }) &&
      !actions.HasSameItems(actions with { CloseApps = [] }), "Changing scene actions invalidates an earlier retry");

string path = Path.Combine(Path.GetTempPath(), $"docuflow-scenes-{Guid.NewGuid():N}.json");
var store = new SettingsStore(path);
try
{
    File.WriteAllText(path, """{"keyboardShortcut":false}""");
    var old = store.Load();
    Check(old.ScenesShortcutEnabled && old.ScenesShortcut == KeyCombo.DefaultScenes && old.Scenes.Length == 0 && !old.KeyboardShortcut,
        "Older settings gain an empty Scenes page and retain existing preferences");
    File.WriteAllText(path, """{"scenes":null,"scenesShortcut":"Ctrl+C"}""");
    var invalid = store.Load();
    Check(invalid.Scenes.Length == 0 && invalid.ScenesShortcut == KeyCombo.DefaultScenes, "Invalid Scenes settings recover to safe defaults");
    store.Save(settings);
    var saved = store.Load();
    Check(saved.ScenesShortcut == "Ctrl+Alt+F23" && !saved.ScenesShortcutEnabled, "Custom shortcut and Off setting survive reload");
    Check(saved.Scenes.Length == 2 && saved.Scenes[0].HasSameItems(settings.Scenes[0]) && saved.Scenes[1].HasSameItems(study),
        "Scene IDs, names, items, and order survive reload");
    File.WriteAllText(path, $$"""{"scenes":[{"id":"{{study.Id}}","name":"Study","items":[{"id":"{{website.Id}}","kind":1,"name":"Reference","target":"https://example.invalid/"}]}]}""");
    var legacyScene = store.Load().Scenes.Single();
    Check(legacyScene.Purpose == ScenePurpose.Custom && !legacyScene.BestPerformance && !legacyScene.OpenGameBar &&
          legacyScene.CloseApps.Length == 0 && legacyScene.Items.Single() == website, "Existing scenes keep their launch-only behavior");
    settings.Scenes = [actions];
    store.Save(settings);
    var reloaded = store.Load().Scenes.Single();
    Check(reloaded.Purpose == ScenePurpose.Gaming && reloaded.HasSameItems(actions), "Scene purpose and Windows actions survive reload");
}
finally
{
    File.Delete(path);
    File.Delete(path + ".tmp");
}

Console.WriteLine("Scene validation and settings persistence passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
}
