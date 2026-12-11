using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Launchers;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private static readonly (ScenePurpose Purpose, string Label, string Description)[] SceneChoices =
    [
        (ScenePurpose.Gaming, "Gaming", "Open your games, launchers and voice chat."),
        (ScenePurpose.Work, "Work", "Open your mail, chat and work apps together."),
        (ScenePurpose.Study, "Study", "Bring up your notes and study files."),
        (ScenePurpose.Chill, "Chill", "Get your music and videos ready."),
        (ScenePurpose.Custom, "Something else", "Name your scene and choose what it does."),
    ];

    private int _sceneStep = -1;
    private bool _firstScene;
    private ScenePurpose? _scenePurpose, _preparedScenePurpose;
    private string _sceneName = "";
    private WorkspaceScene? _editedScene;
    private Guid _sceneDraftId;
    private readonly List<DockPin> _sceneOpen = [], _sceneClose = [];
    private DockPin[] _sceneSuggestions = [];
    private bool _scenePerformance, _sceneGameBar;
    private string? _sceneDraftKey;
    private Button? _sceneCaptureButton;
    private Action? _redrawSceneKeys;
    private bool _capturingSceneKey;
    private TextBlock? _sceneWizardProblem;

    private void StartSceneWizard(WorkspaceScene? scene = null, bool reset = false)
    {
        _firstScene = _vm.SavedScenes.Count == 0;
        _editedScene = scene;
        _sceneDraftId = scene?.Id ?? Guid.NewGuid();
        _sceneDraftKey = _vm.ScenesShortcutEnabled ? _vm.SavedScenesShortcut : null;
        _sceneOpen.Clear();
        _sceneClose.Clear();
        _sceneSuggestions = [];
        _scenePurpose = _preparedScenePurpose = null;
        _sceneName = "";
        _scenePerformance = _sceneGameBar = false;
        _sceneStep = 0;
        if (scene is not null && !reset)
        {
            PrepareScenePreset(scene.Purpose);
            _sceneOpen.Clear();
            _sceneOpen.AddRange(scene.Items);
            _sceneClose.AddRange(scene.CloseApps);
            _sceneName = scene.Name;
            _scenePerformance = scene.BestPerformance;
            _sceneGameBar = scene.OpenGameBar;
            _sceneStep = 1;
        }
        DrawSceneStep();
    }

    private void FinishSceneWizard()
    {
        StopSceneCapture();
        _sceneStep = -1;
        _sceneCaptureButton = null;
        _redrawSceneKeys = null;
        _sceneWizardProblem = null;
        _editedScene = null;
        _sceneOpen.Clear();
        _sceneClose.Clear();
        _sceneSuggestions = [];
        ScenesWizardPanel.Children.Clear();
        RefreshScenes();
        PageScroller.ScrollToTop();
    }

    private void PrepareScenePreset(ScenePurpose purpose)
    {
        _scenePurpose = _preparedScenePurpose = purpose;
        _sceneName = purpose == ScenePurpose.Custom ? "" : purpose.ToString();
        _sceneOpen.Clear();
        _sceneClose.Clear();
        _scenePerformance = _sceneGameBar = purpose == ScenePurpose.Gaming;
        var apps = DockApps();
        var suggested = new List<DockPin>();
        var sites = SuggestedDockSites.Select(site => new DockPin(Guid.NewGuid(), DockPinKind.Website, site.Name, site.Url)).ToArray();
        switch (purpose)
        {
            case ScenePurpose.Gaming:
                SuggestApp(true, "Steam");
                SuggestApp(true, "Discord");
                break;
            case ScenePurpose.Work:
                SuggestSite("Gmail", true);
                SuggestApp(true, "Outlook");
                SuggestApp(true, "Teams");
                SuggestApp(false, "Visual Studio Code", "VS Code");
                SuggestApp(false, "Word");
                SuggestApp(false, "Excel");
                SuggestSite("ChatGPT", false);
                break;
            case ScenePurpose.Study:
                SuggestApp(true, "OneNote");
                SuggestApp(true, "Word");
                if (global::Windows.Storage.UserDataPaths.GetDefault().Downloads is { } downloads && Directory.Exists(downloads))
                    Suggest(FolderPin(downloads, "Downloads"), true);
                SuggestSite("ChatGPT", false);
                SuggestSite("YouTube", false);
                break;
            case ScenePurpose.Chill:
                SuggestApp(true, "Spotify");
                SuggestApp(false, "VLC");
                SuggestSite("YouTube", true);
                break;
        }
        _sceneSuggestions = suggested.ToArray();

        void Suggest(DockPin pin, bool selected)
        {
            if (suggested.Any(saved => saved.SameTarget(pin))) return;
            suggested.Add(pin);
            if (selected) _sceneOpen.Add(pin);
        }

        void SuggestApp(bool selected, params string[] names)
        {
            var match = apps.FirstOrDefault(app => names.Any(name => app.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                ?? apps.FirstOrDefault(app => names.Any(name => app.Name.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase) ||
                    app.Name.StartsWith("Microsoft " + name, StringComparison.OrdinalIgnoreCase)));
            if (match is not null) Suggest(match, selected);
        }

        void SuggestSite(string name, bool selected) => Suggest(sites.First(pin => pin.Name == name), selected);
    }

    private void DrawSceneStep()
    {
        StopSceneCapture();
        _sceneCaptureButton = null;
        _redrawSceneKeys = null;
        ScenesWizardPanel.Children.Clear();
        RefreshScenePageState();
        var body = new StackPanel();
        var card = WorkflowCard(body);
        card.Padding = new Thickness(24, 20, 24, 18);
        ScenesWizardPanel.Children.Add(card);

        int total = _firstScene ? 6 : 4;
        var progress = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        for (int i = 0; i < total; i++)
        {
            var mark = new Border { Height = 4, Width = i == _sceneStep ? 20 : 7, Margin = new Thickness(0, 0, 5, 0),
                CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
            mark.SetResourceReference(Border.BackgroundProperty, i <= _sceneStep ? "Orbit.Accent" : "Orbit.StrokeStrong");
            progress.Children.Add(mark);
        }
        progress.Children.Add(WorkflowText($"Step {_sceneStep + 1} of {total}", "Orbit.Text.Caption"));
        body.Children.Add(progress);

        var (title, description) = _sceneStep switch
        {
            0 => ("What’s this scene for?", "Pick a starting point. DocuFlow suggests apps from this PC."),
            1 => (_sceneName.Length == 0 ? "What should this scene open?" : $"What should {_sceneName} open?",
                "Choose the apps, folders and websites to open in order."),
            2 => ("Close anything first?", "Choose which apps should get a normal close request before the scene opens your items."),
            3 when _scenePurpose == ScenePurpose.Gaming => ("Speed it up?", "Review these optional Windows settings for your gaming scene."),
            3 => ("Anything else?", "These options are mainly for gaming."),
            4 => ("Pick your Scenes key", "This shortcut opens the Scenes wheel. You can change it later in Scenes or Keys."),
            _ => ("Now try it", $"{_sceneName} is saved."),
        };
        var header = WorkflowText(title, "Orbit.Text.Title");
        AutomationProperties.SetHeadingLevel(header, AutomationHeadingLevel.Level2);
        body.Children.Add(header);
        var subtitle = WorkflowText(description, "Orbit.Text.Caption");
        subtitle.Margin = new Thickness(0, 4, 0, 15);
        body.Children.Add(subtitle);
        var content = new StackPanel();
        body.Children.Add(content);

        _sceneWizardProblem = SceneProblem();
        _sceneWizardProblem.Margin = new Thickness(0, 8, 0, 0);
        body.Children.Add(_sceneWizardProblem);
        var footer = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        body.Children.Add(footer);
        var next = DockAction(_sceneStep switch
        {
            3 when !_firstScene => "Save Scene", 4 => "Save my Scene", 5 => "Done", _ => "Next",
        }, Advance);
        next.Style = (Style)FindResource("Orbit.Button.Accent");
        next.IsEnabled = _sceneStep != 0 || _scenePurpose is not null;
        DockPanel.SetDock(next, Dock.Right);
        footer.Children.Add(next);
        var controls = new WrapPanel();
        footer.Children.Add(controls);
        if (_sceneStep is > 0 and < 5)
            controls.Children.Add(DockAction("Back", () => { _sceneStep--; DrawSceneStep(); }));
        controls.Children.Add(DockAction(_sceneStep == 5 ? "Skip for now" : "Cancel", FinishSceneWizard));

        switch (_sceneStep)
        {
            case 0: DrawScenePurposes(content, next); break;
            case 1: DrawSceneOpenItems(content); break;
            case 2: DrawSceneCloseApps(content); break;
            case 3: DrawSceneExtras(content); break;
            case 4: DrawSceneKeyChoices(content); break;
            case 5: DrawSceneTry(content); break;
        }
        PageScroller.ScrollToTop();
        ScenesWizardPanel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

        void Advance()
        {
            switch (_sceneStep)
            {
                case 0:
                    if (_scenePurpose is not { } purpose) return;
                    if (purpose != _preparedScenePurpose) PrepareScenePreset(purpose);
                    break;
                case 1:
                    _sceneName = _sceneName.Trim();
                    if (_sceneName.Length == 0 || _vm.SavedScenes.Any(scene =>
                            scene.Id != _sceneDraftId && scene.Name.Equals(_sceneName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _sceneWizardProblem!.Text = _sceneName.Length == 0 ? "Give this scene a name." : "A scene already uses this name.";
                        return;
                    }
                    break;
                case 3 when !_firstScene: Save(); return;
                case 4: Save(); return;
                case 5: FinishSceneWizard(); return;
            }
            _sceneStep++;
            DrawSceneStep();
        }

        void Save()
        {
            var draft = new WorkspaceScene(_sceneDraftId, _sceneName, _sceneOpen.ToArray())
            {
                Purpose = _scenePurpose ?? ScenePurpose.Custom, CloseApps = _sceneClose.ToArray(),
                BestPerformance = _scenePerformance, OpenGameBar = _sceneGameBar,
            };
            if (draft.Normalize() is not { } validated)
            {
                _sceneWizardProblem!.Text = "Choose at least one app to close, item to open, or Windows option.";
                return;
            }
            WorkspaceScene[] scenes = _editedScene is null ? [.. _vm.SavedScenes, validated]
                : _vm.SavedScenes.Select(scene => scene.Id == validated.Id ? validated : scene).ToArray();
            if (_vm.SaveScenesSetup(scenes, _firstScene, _sceneDraftKey) is { } problem)
            {
                _sceneWizardProblem!.Text = problem;
                return;
            }
            _selectedScene = validated.Id;
            if (_firstScene) { _sceneStep = 5; DrawSceneStep(); }
            else FinishSceneWizard();
        }
    }

    private void DrawScenePurposes(Panel host, Button next)
    {
        var choices = new UniformGrid { Columns = 2 };
        host.Children.Add(choices);
        foreach (var (purpose, label, description) in SceneChoices)
        {
            var button = DockAction(label, () => { });
            var row = new DockPanel();
            var icon = DockWheelView.SceneIcon(purpose, 20);
            icon.Margin = new Thickness(2, 0, 10, 0);
            row.Children.Add(icon);
            var labels = new StackPanel();
            labels.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            labels.Children.Add(new TextBlock { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.83 });
            row.Children.Add(labels);
            button.Content = row;
            button.Tag = purpose;
            button.MinHeight = 63;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(button, label);
            ApplySelection(button);
            button.Click += (_, _) =>
            {
                _scenePurpose = purpose;
                foreach (Button choice in choices.Children) ApplySelection(choice);
                next.IsEnabled = true;
            };
            choices.Children.Add(button);
        }

        void ApplySelection(Button choice) => StyleSceneChoice(choice, (ScenePurpose)choice.Tag == _scenePurpose);
    }

    private void DrawSceneOpenItems(Panel host)
    {
        host.Children.Add(WorkflowText("Scene name", "Orbit.Text.BodyStrong"));
        var name = new TextBox { Text = _sceneName, MaxLength = 80, Margin = new Thickness(0, 5, 0, 12), Padding = new Thickness(8, 5, 8, 5) };
        AutomationProperties.SetName(name, "Scene name");
        name.TextChanged += (_, _) => _sceneName = name.Text;
        host.Children.Add(name);

        var chosen = new WrapPanel { Margin = new Thickness(0, 4, 0, 12) };
        var suggestions = new List<(DockPin Pin, Button Button)>();
        host.Children.Add(chosen);
        var pickedList = new StackPanel { Margin = new Thickness(0, 8, 0, 12) };
        host.Children.Add(pickedList);
        Action refreshSearch = () => { };
        foreach (var pin in _sceneSuggestions)
        {
            var button = ScenePinChoice(pin, _sceneOpen, Render);
            suggestions.Add((pin, button));
            chosen.Children.Add(button);
        }
        refreshSearch = DrawAppPicker(host, pin => ToggleScenePin(_sceneOpen, pin, Render),
            pin => _sceneOpen.Any(item => item.SameTarget(pin)), browse: true, revealOnSearch: true);

        var actions = new WrapPanel();
        host.Children.Add(actions);
        actions.Children.Add(DockAction("+ A folder", () =>
        {
            if (BrowseDockTarget(this, DockPinKind.Folder) is { } path && Directory.Exists(path))
                Add(FolderPin(path, DockFolderName(path)));
        }));
        actions.Children.Add(DockAction("+ A website", () =>
        {
            if (EditLaunchItem(this, DockPinKind.Website, null, _sceneOpen, "scene", "Add website") is { } pin)
                Add(pin);
        }));
        Render();

        void Add(DockPin pin)
        {
            if (_sceneOpen.Any(item => item.SameTarget(pin))) return;
            _sceneOpen.Add(pin);
            Render();
        }

        void Render()
        {
            refreshSearch();
            foreach (var (pin, button) in suggestions)
                StyleSceneChoice(button, _sceneOpen.Any(item => item.SameTarget(pin)));
            pickedList.Children.Clear();
            for (int i = 0; i < _sceneOpen.Count; i++)
            {
                int index = i;
                var pin = _sceneOpen[index];
                var buttons = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                var edit = DockAction("Edit", () =>
                {
                    if (EditLaunchItem(this, pin.Kind, pin, _sceneOpen, "scene", "Save item") is not { } replacement) return;
                    _sceneOpen[index] = replacement;
                    Render();
                });
                AutomationProperties.SetName(edit, $"Edit {pin.Name}");
                buttons.Children.Add(edit);
                var up = DockAction("↑", () => Shift(-1));
                up.IsEnabled = index > 0;
                AutomationProperties.SetName(up, $"Open {pin.Name} earlier");
                buttons.Children.Add(up);
                var down = DockAction("↓", () => Shift(1));
                down.IsEnabled = index < _sceneOpen.Count - 1;
                AutomationProperties.SetName(down, $"Open {pin.Name} later");
                buttons.Children.Add(down);
                var remove = DockAction("Remove", () => { _sceneOpen.RemoveAt(index); Render(); });
                AutomationProperties.SetName(remove, $"Remove {pin.Name}");
                buttons.Children.Add(remove);
                AddWorkflowRow(pickedList, DockWindow.DockGlyph(pin.Kind), pin.Name, "", buttons);

                void Shift(int offset)
                {
                    (_sceneOpen[index], _sceneOpen[index + offset]) = (_sceneOpen[index + offset], _sceneOpen[index]);
                    Render();
                }
            }
        }
    }

    private void DrawSceneCloseApps(Panel host)
    {
        var apps = ForegroundApps.ClosableApps().Select(app => new DockPin(Guid.NewGuid(), DockPinKind.App,
                AppCatalog.NameOf(app.Executable), app.PackageId is { } id ? DockPin.AppFolder + id : app.Executable))
            .Concat(_sceneClose)
            .DistinctBy(app => app.Target, StringComparer.OrdinalIgnoreCase)
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var choices = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        host.Children.Add(choices);
        if (apps.Length == 0)
            host.Children.Add(WorkflowText("There are no app windows to choose from. Open the app you want to add and refresh the list.", "Orbit.Text.Caption"));
        host.Children.Add(DockAction("Refresh open apps", DrawSceneStep));
        var hint = WorkflowText("Apps can ask you to save, or stay running in the notification area. DocuFlow sends the same request as clicking Close.", "Orbit.Text.Caption");
        hint.Margin = new Thickness(0, 6, 0, 0);
        host.Children.Add(hint);
        foreach (var app in apps)
            choices.Children.Add(ScenePinChoice(app, _sceneClose, null));
    }

    private void DrawSceneExtras(Panel host)
    {
        AddOption("Best performance", "Switch Windows to Best performance. This stays on until you change it.",
            _scenePerformance, value => _scenePerformance = value, "\uE945");
        AddOption("Open Xbox Game Bar", "Open Game Bar after the scene launches its items. You can pin the FPS counter in Game Bar.",
            _sceneGameBar, value => _sceneGameBar = value, "\uE7FC");

        void AddOption(string title, string description, bool enabled, Action<bool> change, string glyph)
        {
            var toggle = new CheckBox { Style = (Style)FindResource("Orbit.ToggleSwitch"), IsChecked = enabled };
            AutomationProperties.SetName(toggle, title);
            toggle.Checked += (_, _) => change(true);
            toggle.Unchecked += (_, _) => change(false);
            AddWorkflowRow(host, glyph, title, description, toggle);
        }
    }

    private void DrawSceneKeyChoices(Panel host)
    {
        var choices = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 7) };
        host.Children.Add(choices);
        var selected = WorkflowText("", "Orbit.Text.BodyStrong");
        selected.Margin = new Thickness(0, 4, 0, 6);
        host.Children.Add(selected);
        _redrawSceneKeys = () =>
        {
            selected.Text = _sceneDraftKey is { } key ? $"Selected: {KeyCombo.Display(key)}" : "Scenes key is off";
            foreach (Button choice in choices.Children)
                StyleSceneChoice(choice, Equals(choice.Tag, _sceneDraftKey));
        };
        foreach (var shortcut in new string?[] { _vm.SavedScenesShortcut, KeyCombo.DefaultScenes, "Alt+W", "Ctrl+Alt+2", "Ctrl+Alt+G", null }.Distinct())
        {
            var option = DockAction(shortcut is null ? "Keep the key off" : KeyCombo.Display(shortcut), () => SetSceneDraftKey(shortcut));
            option.Tag = shortcut;
            option.MinHeight = 37;
            choices.Children.Add(option);
        }
        _sceneCaptureButton = DockAction("Press your own key…", () =>
        {
            _capturingSceneKey = true;
            _sceneCaptureButton!.Content = "Press keys or a mouse side button…";
            _sceneCaptureButton.Focus();
        });
        _sceneCaptureButton.LostKeyboardFocus += (_, _) => StopSceneCapture();
        _sceneCaptureButton.PreviewKeyDown += (_, e) =>
        {
            if (!_capturingSceneKey) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab) { StopSceneCapture(); return; }
            e.Handled = true;
            if (key == Key.Escape) { StopSceneCapture(); return; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            CaptureScenesSetupShortcut(KeyCombo.Format(ShortcutInput.HeldModifiers(), (uint)KeyInterop.VirtualKeyFromKey(key)));
        };
        _sceneCaptureButton.PreviewMouseDown += (_, e) =>
        {
            if (_capturingSceneKey && ShortcutInput.MouseKey(e.ChangedButton) is > 0 and var vk)
                e.Handled = CaptureScenesSetupShortcut(KeyCombo.Format(ShortcutInput.HeldModifiers(), vk));
        };
        _sceneCaptureButton.HorizontalAlignment = HorizontalAlignment.Left;
        host.Children.Add(_sceneCaptureButton);
        host.Children.Add(WorkflowText("Use Ctrl or Alt with a key, or use a side button on your mouse.", "Orbit.Text.Caption"));
        _redrawSceneKeys();
    }

    private bool CaptureScenesSetupShortcut(string shortcut)
    {
        if (!_capturingSceneKey || _sceneCaptureButton?.IsKeyboardFocusWithin != true) return false;
        if (KeyCombo.TryParseWheelShortcut(shortcut, out uint modifiers, out uint key))
            SetSceneDraftKey(KeyCombo.Format(modifiers, key));
        else
            _sceneWizardProblem!.Text = "Use Ctrl or Alt with a key, or press a mouse side button.";
        return true;
    }

    private void SetSceneDraftKey(string? shortcut)
    {
        _sceneDraftKey = shortcut;
        StopSceneCapture();
        _sceneWizardProblem!.Text = "";
        _redrawSceneKeys?.Invoke();
    }

    private void StopSceneCapture()
    {
        _capturingSceneKey = false;
        if (_sceneCaptureButton is not null) _sceneCaptureButton.Content = "Press your own key…";
    }

    private void DrawSceneTry(Panel host)
    {
        var key = WorkflowText(_vm.ScenesKeyLabel, "Orbit.Text.Title");
        key.HorizontalAlignment = HorizontalAlignment.Center;
        key.Margin = new Thickness(0, 8, 0, 14);
        host.Children.Add(key);
        var description = WorkflowText(_vm.ScenesShortcutEnabled
            ? "Press your shortcut to open the wheel at the pointer. Pick a slice to run it. Press Esc or click outside to close."
            : "The shortcut is off. You can still open the wheel here.", "Orbit.Text.Body");
        description.TextAlignment = TextAlignment.Center;
        host.Children.Add(description);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 15, 0, 0) };
        var open = DockAction("Open Scenes wheel", _vm.OpenScenesPicker);
        open.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenScenes)));
        var run = DockAction($"Run {_sceneName} now", () => TryScene(_sceneDraftId));
        run.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenScenes)));
        actions.Children.Add(open);
        actions.Children.Add(run);
        host.Children.Add(actions);
    }

    private void StyleSceneChoice(Button button, bool selected)
    {
        button.Style = (Style)FindResource(selected ? "Orbit.Button.Accent" : "Orbit.Button.Standard");
        AutomationProperties.SetItemStatus(button, selected ? "Selected" : "Available");
    }

    private Button ScenePinChoice(DockPin pin, List<DockPin> selected, Action? changed)
    {
        var button = WorkflowButton("");
        button.Margin = new Thickness(0, 0, 8, 6);
        button.Content = SceneItemLabel(pin);
        AutomationProperties.SetName(button, pin.Name);
        StyleSceneChoice(button, selected.Any(item => item.SameTarget(pin)));
        button.Click += (_, _) =>
        {
            ToggleScenePin(selected, pin, changed);
            StyleSceneChoice(button, selected.Any(item => item.SameTarget(pin)));
        };
        return button;
    }

    private static bool ToggleScenePin(List<DockPin> selected, DockPin pin, Action? changed)
    {
        int index = selected.FindIndex(item => item.SameTarget(pin));
        if (index < 0) selected.Add(pin);
        else selected.RemoveAt(index);
        changed?.Invoke();
        return true;
    }
}
