using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Launchers;
using Microsoft.Win32;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private DockWheelView _dockEditorWheel = null!;
    private StackPanel _dockPinDetails = null!, _dockAddPanel = null!;
    private WrapPanel _dockActions = null!;
    private Guid? _pickedDockPin;

    private void BuildDockPage()
    {
        DockPreviewSlot.Child = new LoopingDemo("Dock", "dock-preview.mp4", 620, 360, maxWidth: 620);
        AttachShortcutMousePicker(DockPageKeyButton);
        DockPageKeyButton.PreviewKeyDown += OnWheelShortcutKey;
        DockPageKeyButton.LostKeyboardFocus += OnWheelShortcutLostFocus;
        _dockEditorWheel = new DockWheelView { MaxWidth = 380, Margin = new Thickness(0, 4, 12, 0) };
        _dockEditorWheel.ItemClicked += pin =>
        {
            _pickedDockPin = pin.Id;
            _dockEditorWheel.Highlight(pin.Id);
            DrawDockPinDetails();
        };
        _dockEditorWheel.MoveRequested += MoveDockPin;
        _dockPinDetails = new StackPanel();
        var layout = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        layout.Children.Add(_dockEditorWheel);
        var details = WorkflowCard(_dockPinDetails);
        details.Margin = new Thickness(0, 17, 0, 0);
        details.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(details, 1);
        layout.Children.Add(details);
        DockSetupPanel.Children.Add(layout);
        _dockActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
        DockSetupPanel.Children.Add(_dockActions);
        _dockAddPanel = new StackPanel { Visibility = Visibility.Collapsed };
        DockSetupPanel.Children.Add(_dockAddPanel);
        RefreshDockPins();
    }

    private void OnDockSetup(object sender, RoutedEventArgs e) => StartDockSetup();
    private void OnDockKey(object sender, RoutedEventArgs e) => OnWheelShortcutClick(sender, e);

    private void OnDockKeyToggle(object sender, RoutedEventArgs e)
    {
        _vm.DockShortcutEnabled = !_vm.DockShortcutEnabled;
        DockPageKeyButton.Focus();
    }

    private void RefreshDockPageState()
    {
        bool configuring = _dockStep >= 0;
        DockWizardPanel.Visibility = configuring ? Visibility.Visible : Visibility.Collapsed;
        DockOverview.Visibility = !configuring && _vm.DockPins.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DockSetupPanel.Visibility = !configuring && _vm.DockPins.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshDockPins()
    {
        var pins = _vm.DockPins;
        _pickedDockPin = pins.FirstOrDefault(item => item.Id == _pickedDockPin)?.Id ?? pins.FirstOrDefault()?.Id;
        _dockEditorWheel.SetPins(pins, "Dock", "Drag to move", _pickedDockPin);
        DrawDockPinDetails();
        _dockActions.Children.Clear();
        foreach (var (label, action) in new (string, Action)[]
        {
            ("+ App", PickDockApp), ("+ Website", AddDockWebsite), ("+ Folder", AddDockFolder),
            ("+ Group", () => EditDockGroup(null)), ("Set it up again", StartDockSetup), ("Remove Dock", RemoveDock),
        })
        {
            var button = DockAction(label, action);
            if (label is "+ App" or "+ Website" or "+ Folder")
                button.IsEnabled = pins.Count < DockPin.WheelCapacity;
            _dockActions.Children.Add(button);
        }
        var open = DockAction("Open Dock", _vm.OpenDock);
        open.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenDock)));
        _dockActions.Children.Add(open);
        if (pins.Count == 0) CloseDockAddPanel();
        RefreshDockPageState();
    }

    private void DrawDockPinDetails()
    {
        _dockPinDetails.Children.Clear();
        if (_vm.DockPins.FirstOrDefault(pin => pin.Id == _pickedDockPin) is not { } pin) return;
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var icon = DockWheelView.PinIcon(pin, 34);
        icon.Margin = new Thickness(0, 0, 10, 0);
        heading.Children.Add(icon);
        heading.Children.Add(WorkflowText(pin.Name, "Orbit.Text.Subtitle"));
        _dockPinDetails.Children.Add(heading);
        var description = WorkflowText(pin.Kind == DockPinKind.Group ? string.Join(", ", pin.Items!.Select(item => item.Name)) :
            pin.Target.StartsWith(DockPin.AppFolder, StringComparison.OrdinalIgnoreCase) ? "Installed app" : pin.Target, "Orbit.Text.Caption");
        description.TextTrimming = TextTrimming.CharacterEllipsis;
        description.MaxHeight = 32;
        description.ToolTip = description.Text;
        _dockPinDetails.Children.Add(description);
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 4) };
        if (pin.Kind != DockPinKind.Group)
        {
            var launch = DockAction("Open it now", () => _vm.LaunchDockPin(pin));
            launch.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenDock)));
            actions.Children.Add(launch);
        }
        actions.Children.Add(DockAction("Edit", () => { if (pin.Kind == DockPinKind.Group) EditDockGroup(pin); else EditDockPin(pin.Kind, pin); }));
        actions.Children.Add(DockAction("Remove", () => RemoveDockPin(pin)));
        var order = _vm.DockPins.ToList();
        int index = order.FindIndex(item => item.Id == pin.Id);
        var up = DockAction("Move earlier", () => MoveDockPin(pin.Id, order[index - 1].Id));
        up.IsEnabled = index > 0;
        var down = DockAction("Move later", () => MoveDockPin(pin.Id, order[index + 1].Id));
        down.IsEnabled = index >= 0 && index < order.Count - 1;
        actions.Children.Add(up);
        actions.Children.Add(down);
        _dockPinDetails.Children.Add(actions);
        _dockPinDetails.Children.Add(WorkflowText("Drag slices on the wheel to rearrange them.", "Orbit.Text.Caption"));
    }

    private void MoveDockPin(Guid id, Guid target)
    {
        var pins = _vm.DockPins.ToList();
        int from = pins.FindIndex(pin => pin.Id == id), to = pins.FindIndex(pin => pin.Id == target);
        if (from < 0 || to < 0 || from == to) return;
        var pin = pins[from];
        pins.RemoveAt(from);
        pins.Insert(to, pin);
        _pickedDockPin = id;
        _vm.SetDockPins(pins.ToArray());
    }

    private void RemoveDock()
    {
        if (MessageBox.Show(this, "Remove all pins from your Dock?", "Remove Dock", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _vm.SetDockPins([]);
        DockSetupButton.Focus();
    }

    private void RemoveDockPin(DockPin pin)
    {
        // Removing a group brings its items back to the wheel.
        _vm.SetDockPins(_vm.DockPins.SelectMany(item => item.Id == pin.Id ? (item.Items ?? []) : [item]).ToArray());
        if (_vm.DockPins.Count == 0) DockSetupButton.Focus();
    }

    private void EditDockPin(DockPinKind kind, DockPin? existing)
    {
        if (EditLaunchItem(this, kind, existing, _vm.DockPins, "Dock", "Save pin") is not { } saved) return;
        _vm.SetDockPins(existing is null ? [.. _vm.DockPins, saved]
            : _vm.DockPins.Select(pin => pin.Id == saved.Id ? saved : pin).ToArray());
    }

    private void OpenDockAddPanel(string title, Action<Panel> fill)
    {
        CloseDockAddPanel();
        var body = new StackPanel();
        body.Children.Add(WorkflowText(title, "Orbit.Text.BodyStrong"));
        fill(body);
        body.Children.Add(DockAction("Cancel", CloseDockAddPanel));
        _dockAddPanel.Children.Add(WorkflowCard(body));
        _dockAddPanel.Visibility = Visibility.Visible;
        _dockAddPanel.BringIntoView();
    }

    private void CloseDockAddPanel()
    {
        _dockAddPanel.Visibility = Visibility.Collapsed;
        _dockAddPanel.Children.Clear();
    }

    private void PickDockApp() => OpenDockAddPanel("Pick an app", body =>
        DrawAppPicker(body, pin => AddDockPin(pin), pin => _vm.DockPins.Any(item => item.SameTarget(pin)), browse: true));

    private void AddDockFolder()
    {
        if (BrowseDockTarget(this, DockPinKind.Folder) is { } path)
            AddDockPin(FolderPin(path, DockFolderName(path)));
    }

    private void AddDockWebsite() => OpenDockAddPanel("Add a website", body =>
    {
        var address = DockField(body, "Address");
        var name = DockField(body, "Name in the Dock");
        name.MaxLength = 80;
        var browsers = AddDockBrowserChoice(body, null);
        body.Children.Add(WorkflowText("Spotify playlist links open in Spotify when no browser is selected.", "Orbit.Text.Caption"));
        var problem = WorkflowText("", "Orbit.Text.Caption");
        problem.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        body.Children.Add(DockAction("Add to Dock", Save));
        body.Children.Add(problem);
        address.Focus();
        void Save()
        {
            if (MakeDockWebsite(address.Text) is not { } pin)
            {
                problem.Text = "Enter a valid web address, such as example.com.";
                return;
            }
            string title = name.Text.Trim();
            AddDockPin(pin with { Name = title.Length > 0 ? title : pin.Name, Browser = ((DockBrowser?)browsers.SelectedItem)?.Program });
        }
    });

    private bool AddDockPin(DockPin pin)
    {
        if (_vm.DockPins.Count >= DockPin.WheelCapacity) return false;
        if ((pin with { Id = Guid.NewGuid() }).Normalize() is not { } valid) return false;
        if (_vm.DockPins.Any(item => item.SameTarget(valid)))
        {
            MessageBox.Show(this, "This item is already in your Dock.", "Dock");
            return false;
        }
        _pickedDockPin = valid.Id;
        _vm.SetDockPins([.. _vm.DockPins, valid]);
        CloseDockAddPanel();
        return true;
    }

    private void EditDockGroup(DockPin? group)
    {
        var candidates = (group?.Items ?? []).Concat(_vm.DockPins.Where(pin => pin.Kind != DockPinKind.Group)).ToArray();
        if (candidates.Length == 0) return;
        OpenDockAddPanel(group is null ? "Add a group" : "Edit group", body =>
        {
            var title = DockField(body, "Group name");
            title.MaxLength = 80;
            title.Text = group?.Name ?? "";
            body.Children.Add(WorkflowText("Choose the pins to show when you open this group.", "Orbit.Text.Caption"));
            var choices = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
            body.Children.Add(choices);
            var options = candidates.Select(pin => (pin, option: new CheckBox
            {
                Content = pin.Name, IsChecked = group?.Items?.Any(item => item.Id == pin.Id) == true, Margin = new Thickness(0, 0, 12, 8),
            })).ToArray();
            foreach (var (_, option) in options) choices.Children.Add(option);
            var error = WorkflowText("", "Orbit.Text.Caption");
            error.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
            body.Children.Add(DockAction("Save group", () =>
            {
                string name = title.Text.Trim();
                var children = options.Where(pair => pair.option.IsChecked == true).Select(pair => pair.pin).ToArray();
                if (name.Length == 0 || children.Length is 0 or > DockPin.WheelCapacity)
                {
                    error.Text = "Choose a name and one to eight items.";
                    return;
                }
                var ids = children.Select(pin => pin.Id).ToHashSet();
                var pin = new DockPin(group?.Id ?? Guid.NewGuid(), DockPinKind.Group, name, "") { Items = children };
                var root = new List<DockPin>();
                bool inserted = false;
                foreach (var item in _vm.DockPins)
                {
                    if (item.Id == pin.Id || (group is null && !inserted && ids.Contains(item.Id)))
                    {
                        root.Add(pin);
                        inserted = true;
                    }
                    else if (!ids.Contains(item.Id)) root.Add(item);
                }
                if (!inserted) root.Add(pin);
                root.AddRange((group?.Items ?? []).Where(item => !ids.Contains(item.Id)));
                _pickedDockPin = pin.Id;
                _vm.SetDockPins(root.ToArray());
                CloseDockAddPanel();
            }));
            body.Children.Add(error);
            title.Focus();
        });
    }

    private TextBox DockField(Panel body, string label)
    {
        body.Children.Add(WorkflowText(label, "Orbit.Text.Caption"));
        var field = new TextBox { Margin = new Thickness(0, 3, 0, 9), Padding = new Thickness(7, 4, 7, 4) };
        AutomationProperties.SetName(field, label);
        body.Children.Add(field);
        return field;
    }

    private sealed record DockBrowser(string Name, string? Program);

    private ComboBox AddDockBrowserChoice(Panel body, string? selected)
    {
        var browsers = new List<DockBrowser> { new("Your default browser", null) };
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        foreach (var (name, path) in new[]
        {
            ("Chrome", Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe")),
            ("Edge", Path.Combine(x86, "Microsoft", "Edge", "Application", "msedge.exe")),
            ("Firefox", Path.Combine(pf, "Mozilla Firefox", "firefox.exe")),
            ("Brave", Path.Combine(pf, "BraveSoftware", "Brave-Browser", "Application", "brave.exe")),
        })
            if (File.Exists(path)) browsers.Add(new(name, path));
        if (selected is not null && !browsers.Any(browser => string.Equals(browser.Program, selected, StringComparison.OrdinalIgnoreCase)))
            browsers.Add(new(Path.GetFileNameWithoutExtension(selected), selected));
        body.Children.Add(WorkflowText("Open in", "Orbit.Text.Caption"));
        var picker = new ComboBox { ItemsSource = browsers, DisplayMemberPath = nameof(DockBrowser.Name), Margin = new Thickness(0, 3, 0, 9) };
        picker.SelectedItem = browsers.First(browser => string.Equals(browser.Program, selected, StringComparison.OrdinalIgnoreCase));
        AutomationProperties.SetName(picker, "Open in browser");
        body.Children.Add(picker);
        return picker;
    }

    private DockPin? EditLaunchItem(Window owner, DockPinKind kind, DockPin? existing, IReadOnlyList<DockPin> items, string collection, string saveLabel)
    {
        string kindName = kind.ToString().ToLowerInvariant();
        var body = new StackPanel { Margin = new Thickness(18) };
        var dialog = new Window
        {
            Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Title = existing is null ? $"Add {kindName} to {collection}" : $"Edit {kindName}",
            Width = 470, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, Content = body,
        };
        dialog.SetResourceReference(BackgroundProperty, "Orbit.Surface");
        var name = new TextBox { Text = existing?.Name ?? "", MaxLength = 80, Margin = new Thickness(0, 4, 0, 12) };
        var target = new TextBox { Text = existing?.Target ?? "", Margin = new Thickness(0, 4, 6, 0), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(name, collection == "Dock" ? "Pin name" : "Item name");
        string field = kind == DockPinKind.Website ? "Website address" : $"{kind} path";
        AutomationProperties.SetName(target, field);
        body.Children.Add(WorkflowText("Name", "RowTitle"));
        body.Children.Add(name);
        body.Children.Add(WorkflowText(field, "RowTitle"));
        var location = new DockPanel();
        if (kind != DockPinKind.Website)
        {
            var browse = WorkflowButton("Browse…");
            DockPanel.SetDock(browse, Dock.Right);
            browse.Click += (_, _) =>
            {
                string? picked = BrowseDockTarget(dialog, kind);
                if (picked is null) return;
                target.Text = picked;
                if (string.IsNullOrWhiteSpace(name.Text))
                {
                    string suggested = kind == DockPinKind.App ? AppCatalog.NameOf(picked)
                        : Path.GetFileName(Path.TrimEndingDirectorySeparator(picked));
                    name.Text = suggested.Length > 0 ? suggested : picked;
                }
            };
            location.Children.Add(browse);
        }
        location.Children.Add(target);
        body.Children.Add(location);
        var browser = collection == "Dock" && kind == DockPinKind.Website ? AddDockBrowserChoice(body, existing?.Browser) : null;
        var problem = WorkflowText("", "RowHint");
        problem.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        body.Children.Add(problem);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = WorkflowButton("Cancel");
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = WorkflowButton(saveLabel);
        save.IsDefault = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        body.Children.Add(buttons);
        DockPin? result = null;
        save.Click += (_, _) =>
        {
            string address = target.Text.Trim();
            if (kind == DockPinKind.Website && !address.Contains("://", StringComparison.Ordinal) && !address.Contains(':'))
                address = "https://" + address;
            string title = name.Text.Trim();
            if (title.Length == 0 && kind == DockPinKind.Website && Uri.TryCreate(address, UriKind.Absolute, out var uri))
                title = uri.IdnHost;
            result = (new DockPin(existing?.Id ?? Guid.NewGuid(), kind, title, address) { Browser = ((DockBrowser?)browser?.SelectedItem)?.Program }).Normalize();
            if (result is null)
            {
                problem.Text = kind == DockPinKind.Website ? "Enter a name and an HTTP or HTTPS address."
                    : kind == DockPinKind.App ? "Enter a name and choose an app or Windows shortcut."
                    : "Enter a name and choose a folder.";
                return;
            }
            if (items.Any(pin => pin.Id != result.Id && pin.SameTarget(result)))
            {
                problem.Text = collection == "Dock" ? "That item is already pinned." : "That item is already in this scene.";
                return;
            }
            dialog.DialogResult = true;
        };
        dialog.Loaded += (_, _) => (existing is null && kind == DockPinKind.Website ? target : name).Focus();
        return dialog.ShowDialog() == true ? result : null;
    }

    private static string? BrowseDockTarget(Window owner, DockPinKind kind)
    {
        if (kind == DockPinKind.Folder)
        {
            var folder = new OpenFolderDialog { Title = "Choose a folder" };
            return folder.ShowDialog(owner) == true ? folder.FolderName : null;
        }
        var app = new OpenFileDialog
        {
            Title = "Choose an app", Filter = "Apps or Windows shortcuts (*.exe;*.lnk)|*.exe;*.lnk",
            DereferenceLinks = false, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        };
        return app.ShowDialog(owner) == true ? app.FileName : null;
    }
}
