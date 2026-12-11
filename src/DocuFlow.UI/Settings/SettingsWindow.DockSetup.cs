using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Launchers;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private static readonly (string Name, string Url)[] SuggestedDockSites =
    [
        ("YouTube", "https://www.youtube.com/"), ("WhatsApp Web", "https://web.whatsapp.com/"),
        ("Gmail", "https://mail.google.com/"), ("ChatGPT", "https://chatgpt.com/"), ("Instagram", "https://www.instagram.com/"),
    ];
    private DockPin[]? _dockApps;
    private readonly List<DockPin> _dockDraft = [];
    private int _dockStep = -1;
    private string? _dockDraftKey;
    private TextBlock? _dockWizardProblem;
    private Button? _dockCaptureButton;
    private bool _capturingDockKey;

    private void StartDockSetup()
    {
        _dockDraft.Clear();
        _dockDraft.AddRange(_vm.DockPins);
        if (_dockDraft.Count == 0)
            _dockDraft.AddRange(DockApps().Where(pin => IsSuggestedApp(pin.Name)).Take(4));
        _dockDraftKey = _vm.DockShortcutEnabled ? _vm.SavedDockShortcut : null;
        _dockStep = 0;
        RefreshDockPageState();
        DrawDockStep();
        PageScroller.ScrollToTop();
    }

    private void FinishDockSetup()
    {
        _capturingDockKey = false;
        _dockStep = -1;
        _dockDraft.Clear();
        DockWizardPanel.Children.Clear();
        _dockCaptureButton = null;
        _dockWizardProblem = null;
        RefreshDockPageState();
        PageScroller.ScrollToTop();
    }

    private DockPin[] DockApps() => _dockApps ??= InstalledCornerApps()
        .Select(app => new DockPin(Guid.NewGuid(), DockPinKind.App, app.Name, app.IsAppId ? DockPin.AppFolder + app.Target : app.Target).Normalize())
        .OfType<DockPin>()
        .Concat(AppCatalog.Installed.Select(app => new DockPin(Guid.NewGuid(), DockPinKind.App, app.Name, app.Program).Normalize()).OfType<DockPin>())
        .OrderBy(pin => pin.Target.StartsWith(DockPin.AppFolder, StringComparison.OrdinalIgnoreCase))
        .DistinctBy(pin => pin.Name, StringComparer.OrdinalIgnoreCase)
        .OrderBy(pin => pin.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

    private static bool IsSuggestedApp(string name) => name is
        "Google Chrome" or "Discord" or "WhatsApp" or "Visual Studio Code" or "VS Code" or "Microsoft Edge" or "Steam" or
        "Microsoft Teams" or "Word" or "Excel" or "PowerPoint" or "Outlook" or "Notepad" or "OneNote" or "File Explorer";

    private void DrawDockStep()
    {
        _capturingDockKey = false;
        _dockCaptureButton = null;
        DockWizardPanel.Children.Clear();
        var body = new StackPanel();
        var card = WorkflowCard(body);
        card.Padding = new Thickness(24, 20, 24, 20);
        DockWizardPanel.Children.Add(card);
        var step = WorkflowText($"Step {_dockStep + 1} of 5", "Orbit.Text.Caption");
        step.Margin = new Thickness(0, 0, 0, 10);
        body.Children.Add(step);
        string[] titles = ["Which apps do you use most?", "Any websites?", "Folders you open a lot?", "Pick your key", "Now try it"];
        string[] descriptions = [
            "Pick the apps you want on your Dock. Use search to find another installed app.",
            "They open straight in your browser. Pick the ones you visit every day.",
            "Choose the folders you want to open from the wheel.",
            "Choose a shortcut to open your Dock from wherever you are.",
            "Your Dock is saved. Try opening it at the pointer.",
        ];
        body.Children.Add(WorkflowText(titles[_dockStep], "Orbit.Text.Title"));
        var subtitle = WorkflowText(descriptions[_dockStep], "Orbit.Text.Body");
        subtitle.Margin = new Thickness(0, 5, 0, 14);
        body.Children.Add(subtitle);
        var contents = new StackPanel();
        body.Children.Add(contents);
        _dockWizardProblem = WorkflowText("", "Orbit.Text.Caption");
        _dockWizardProblem.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        _dockWizardProblem.Margin = new Thickness(0, 8, 0, 0);
        AutomationProperties.SetLiveSetting(_dockWizardProblem, AutomationLiveSetting.Polite);
        body.Children.Add(_dockWizardProblem);
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        body.Children.Add(footer);
        var next = DockAction(_dockStep switch { 3 => "Save my Dock", 4 => "Done", _ => "Next" }, Advance);
        next.Style = (Style)FindResource("Orbit.Button.Accent");
        DockPanel.SetDock(next, Dock.Right);
        footer.Children.Add(next);
        var secondary = new StackPanel { Orientation = Orientation.Horizontal };
        footer.Children.Add(secondary);
        var count = WorkflowText("", "Orbit.Text.Caption");
        count.VerticalAlignment = VerticalAlignment.Center;
        if (_dockStep < 4)
        {
            if (_dockStep > 0) secondary.Children.Add(DockAction("Back", () => { _dockStep--; DrawDockStep(); }));
            secondary.Children.Add(DockAction("Cancel", FinishDockSetup));
            secondary.Children.Add(count);
        }
        void UpdateCount() => count.Text = $"{_dockDraft.Count} of {Math.Max(DockPin.WheelCapacity, _vm.DockPins.Count)} picked";
        UpdateCount();

        switch (_dockStep)
        {
            case 0: DrawAppPicker(contents, pin => ToggleDockPick(pin, UpdateCount), IsDockPicked, browse: true, preferred: true); break;
            case 1: DrawDockWebsites(contents, UpdateCount); break;
            case 2: DrawDockFolders(contents, UpdateCount); break;
            case 3: DrawDockKeyPicker(contents); break;
            case 4:
                var key = WorkflowText(_vm.DockKeyLabel, "Orbit.Text.Title");
                key.Margin = new Thickness(0, 10, 0, 10);
                key.HorizontalAlignment = HorizontalAlignment.Center;
                contents.Children.Add(key);
                var open = DockAction("Open Dock", _vm.OpenDock);
                open.HorizontalAlignment = HorizontalAlignment.Center;
                open.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding(nameof(SettingsViewModel.CanOpenDock)));
                contents.Children.Add(open);
                var hint = WorkflowText("Point at a slice and click. Esc or a click outside closes the wheel.", "Orbit.Text.Caption");
                hint.HorizontalAlignment = HorizontalAlignment.Center;
                contents.Children.Add(hint);
                secondary.Children.Add(DockAction("Skip for now", FinishDockSetup));
                break;
        }

        void Advance()
        {
            if (_dockStep == 4) { FinishDockSetup(); return; }
            if (_dockStep == 3)
            {
                if (_vm.SaveDockSetup(_dockDraft.ToArray(), _dockDraftKey) is { } problem)
                {
                    ShowDockWizardProblem(problem);
                    return;
                }
            }
            _dockStep++;
            DrawDockStep();
            DockWizardPanel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    private Action DrawAppPicker(Panel host, Func<DockPin, bool> choose, Func<DockPin, bool> selected, bool browse,
        bool preferred = false, bool revealOnSearch = false)
    {
        var results = new WrapPanel();
        var search = new TextBox { Margin = new Thickness(0, 6, 0, 10), Padding = new Thickness(8, 5, 8, 5) };
        AutomationProperties.SetName(search, "Search for an app");
        host.Children.Add(WorkflowText("Search for an app", "Orbit.Text.Caption"));
        host.Children.Add(search);
        host.Children.Add(new ScrollViewer { Content = results, MaxHeight = 224, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var noResults = WorkflowText("", "Orbit.Text.Caption");
        host.Children.Add(noResults);
        if (browse) host.Children.Add(DockAction("Browse for an app…", () =>
        {
            if (BrowseDockTarget(this, DockPinKind.App) is { } path)
            {
                string name = AppCatalog.NameOf(path);
                if (choose(new(Guid.NewGuid(), DockPinKind.App, name[..Math.Min(80, name.Length)], path))) Render();
            }
        }));
        search.TextChanged += (_, _) => Render();
        Render();
        return () =>
        {
            foreach (Button button in results.Children)
                ApplySelection(button, (DockPin)button.Tag);
        };

        void Render()
        {
            results.Children.Clear();
            string query = search.Text.Trim();
            if (revealOnSearch && query.Length == 0)
            {
                noResults.Visibility = Visibility.Collapsed;
                return;
            }
            var apps = DockApps().Where(pin => query.Length > 0
                ? pin.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                : !preferred || IsSuggestedApp(pin.Name)).ToArray();
            if (preferred && query.Length == 0 && apps.Length == 0) apps = DockApps().Take(12).ToArray();
            noResults.Text = apps.Length == 0 ? "No installed apps match." : "";
            noResults.Visibility = apps.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var pin in apps)
            {
                var button = WorkflowButton("");
                button.Tag = pin;
                button.Margin = new Thickness(0, 0, 8, 6);
                button.Click += (_, _) => { if (choose(pin)) ApplySelection(button, pin); };
                AutomationProperties.SetName(button, pin.Name);
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                var icon = DockWheelView.PinIcon(pin, 18);
                icon.Margin = new Thickness(0, 0, 7, 0);
                line.Children.Add(icon);
                line.Children.Add(WorkflowText(pin.Name, "Orbit.Text.Body"));
                button.Content = line;
                ApplySelection(button, pin);
                results.Children.Add(button);
            }
        }

        void ApplySelection(Button button, DockPin pin)
        {
            bool picked = selected(pin);
            button.Style = (Style)FindResource(picked ? "Orbit.Button.Accent" : "Orbit.Button.Standard");
            AutomationProperties.SetItemStatus(button, picked ? "Picked" : "Available");
        }
    }

    private bool IsDockPicked(DockPin choice) => _dockDraft.Any(pin => pin.SameTarget(choice));

    private bool ToggleDockPick(DockPin pin, Action changed)
    {
        var picked = _dockDraft.FirstOrDefault(item => item.SameTarget(pin));
        if (picked is not null) _dockDraft.Remove(picked);
        else
        {
            if (_dockDraft.Count >= Math.Max(DockPin.WheelCapacity, _vm.DockPins.Count))
            {
                ShowDockWizardProblem("Your Dock is full. Remove an item first.");
                return false;
            }
            if ((pin with { Id = Guid.NewGuid() }).Normalize() is not { } valid) return false;
            _dockDraft.Add(valid);
        }
        ShowDockWizardProblem("");
        changed();
        return true;
    }

    private void DrawDockWebsites(Panel body, Action changed)
    {
        var choices = new WrapPanel();
        body.Children.Add(choices);
        var address = new TextBox { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 7, 6, 4) };
        AutomationProperties.SetName(address, "Your own website");
        var entry = new DockPanel();
        var add = DockAction("Add", AddAddress);
        DockPanel.SetDock(add, Dock.Right);
        entry.Children.Add(add);
        entry.Children.Add(address);
        body.Children.Add(WorkflowText("Your own website", "Orbit.Text.Caption"));
        body.Children.Add(entry);
        body.Children.Add(WorkflowText("Spotify playlist links open in Spotify when it’s installed.", "Orbit.Text.Caption"));
        address.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; AddAddress(); } };
        UpdateChoices();
        void UpdateChoices()
        {
            choices.Children.Clear();
            var sites = SuggestedDockSites.Select(site => new DockPin(Guid.NewGuid(), DockPinKind.Website, site.Name, site.Url));
            foreach (var site in sites.Concat(_dockDraft.Where(pin => pin.Kind == DockPinKind.Website)).DistinctBy(pin => pin.Target))
                choices.Children.Add(DockChoice(site, changed, UpdateChoices));
        }
        void AddAddress()
        {
            var site = MakeDockWebsite(address.Text);
            if (site is null) { ShowDockWizardProblem("Enter a valid web address, such as example.com."); return; }
            if (IsDockPicked(site)) { ShowDockWizardProblem("That website is already picked."); return; }
            if (ToggleDockPick(site, changed)) { address.Clear(); UpdateChoices(); }
        }
    }

    private void DrawDockFolders(Panel body, Action changed)
    {
        var standard = new[]
        {
            FolderPin(global::Windows.Storage.UserDataPaths.GetDefault().Downloads, "Downloads"),
            FolderPin(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documents"),
            FolderPin(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Desktop"),
            FolderPin(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Pictures"),
        };
        var choices = new WrapPanel();
        body.Children.Add(choices);
        body.Children.Add(DockAction("Choose another folder…", () =>
        {
            if (BrowseDockTarget(this, DockPinKind.Folder) is not { } path) return;
            var pin = FolderPin(path, DockFolderName(path));
            if (IsDockPicked(pin)) { ShowDockWizardProblem("That folder is already picked."); return; }
            if (ToggleDockPick(pin, changed)) Render();
        }));
        Render();
        void Render()
        {
            choices.Children.Clear();
            foreach (var pin in standard.Where(pin => Directory.Exists(pin.Target)).Concat(_dockDraft.Where(pin => pin.Kind == DockPinKind.Folder))
                         .DistinctBy(pin => pin.Target, StringComparer.OrdinalIgnoreCase))
                choices.Children.Add(DockChoice(pin, changed, Render));
        }
    }

    private Button DockChoice(DockPin pin, Action changed, Action render)
    {
        var choice = DockAction(pin.Name, () => { if (ToggleDockPick(pin, changed)) render(); });
        if (IsDockPicked(pin)) choice.Style = (Style)FindResource("Orbit.Button.Accent");
        AutomationProperties.SetItemStatus(choice, IsDockPicked(pin) ? "Picked" : "Available");
        return choice;
    }

    private void DrawDockKeyPicker(Panel body)
    {
        var presets = new WrapPanel();
        body.Children.Add(presets);
        var keys = new[] { KeyCombo.DefaultDock, "Alt+Q", "Ctrl+Alt+1", "Ctrl+Shift+Space" };
        foreach (string key in keys)
            presets.Children.Add(DockAction(KeyCombo.Display(key), () => SetDockDraftKey(key)));
        var off = DockAction("Keep the key off", () => SetDockDraftKey(null));
        presets.Children.Add(off);
        var value = WorkflowText("", "Orbit.Text.BodyStrong");
        value.Margin = new Thickness(0, 8, 0, 4);
        body.Children.Add(value);
        _dockCaptureButton = DockAction("Press your own key…", () =>
        {
            _capturingDockKey = true;
            _dockCaptureButton!.Content = "Press keys or a mouse side button…";
            _dockCaptureButton.Focus();
        });
        _dockCaptureButton.LostKeyboardFocus += (_, _) => StopDockCapture();
        _dockCaptureButton.PreviewKeyDown += (_, e) =>
        {
            if (!_capturingDockKey) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab) { StopDockCapture(); return; }
            e.Handled = true;
            if (key == Key.Escape) { StopDockCapture(); return; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            CaptureDockSetupShortcut(KeyCombo.Format(ShortcutInput.HeldModifiers(), (uint)KeyInterop.VirtualKeyFromKey(key)));
        };
        _dockCaptureButton.PreviewMouseDown += (_, e) =>
        {
            if (_capturingDockKey && ShortcutInput.MouseKey(e.ChangedButton) is > 0 and var vk)
                e.Handled = CaptureDockSetupShortcut(KeyCombo.Format(ShortcutInput.HeldModifiers(), vk));
        };
        body.Children.Add(_dockCaptureButton);
        value.Text = _dockDraftKey is null ? "Dock key is off" : $"Selected: {KeyCombo.Display(_dockDraftKey)}";
        _dockCaptureButton.Tag = value;
    }

    private void SetDockDraftKey(string? key)
    {
        _dockDraftKey = key;
        StopDockCapture();
        if (_dockCaptureButton?.Tag is TextBlock label)
            label.Text = key is null ? "Dock key is off" : $"Selected: {KeyCombo.Display(key)}";
        ShowDockWizardProblem("");
    }

    private bool CaptureDockSetupShortcut(string combo)
    {
        if (!_capturingDockKey || _dockCaptureButton?.IsKeyboardFocusWithin != true) return false;
        if (KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key))
            SetDockDraftKey(KeyCombo.Format(modifiers, key));
        else
            ShowDockWizardProblem("Use Ctrl or Alt with a key, or press a mouse side button.");
        return true;
    }

    private void StopDockCapture()
    {
        _capturingDockKey = false;
        if (_dockCaptureButton is not null) _dockCaptureButton.Content = "Press your own key…";
    }

    private void ShowDockWizardProblem(string problem)
    {
        if (_dockWizardProblem is not null) _dockWizardProblem.Text = problem;
    }

    private Button DockAction(string label, Action action)
    {
        var button = WorkflowButton(label);
        button.Margin = new Thickness(0, 0, 8, 6);
        button.Click += (_, _) => action();
        return button;
    }

    private static DockPin FolderPin(string path, string label) => new(Guid.NewGuid(), DockPinKind.Folder, label, path);

    private static string DockFolderName(string path)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (name.Length == 0) name = path;
        return name[..Math.Min(80, name.Length)];
    }

    private static DockPin? MakeDockWebsite(string text)
    {
        string address = text.Trim();
        if (address.Length == 0) return null;
        if (!address.Contains("://", StringComparison.Ordinal) && !address.Contains(':')) address = "https://" + address;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Host.Length is 0 or > 80) return null;
        return new DockPin(Guid.NewGuid(), DockPinKind.Website, uri.IdnHost, uri.AbsoluteUri).Normalize();
    }
}
