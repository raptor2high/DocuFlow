using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Launchers;
using Microsoft.Win32;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private StackPanel _dockPinsHost = null!;

    private void BuildDockPage()
    {
        DockPreviewSlot.Child = new LoopingDemo("Dock", "dock-preview.mp4", 620, 360, maxWidth: 620);

        var open = WorkflowButton("Open Dock");
        open.Click += (_, _) => _vm.OpenDock();
        open.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenDock)));
        AddWorkflowRow(DockSetupPanel, "\uECA5", "Your Dock pins", "Add and arrange the items in your Dock.", open);

        var addButtons = new WrapPanel { Margin = new Thickness(0, 4, 0, 12) };
        foreach (var kind in Enum.GetValues<DockPinKind>())
        {
            var add = WorkflowButton($"Add {kind.ToString().ToLowerInvariant()}");
            add.Margin = new Thickness(0, 0, 8, 4);
            add.Click += (_, _) => EditDockPin(kind, null);
            addButtons.Children.Add(add);
        }
        DockSetupPanel.Children.Add(addButtons);
        _dockPinsHost = new StackPanel();
        DockSetupPanel.Children.Add(_dockPinsHost);
        RefreshDockPins();
    }

    private void OnDockSetup(object sender, RoutedEventArgs e)
    {
        bool show = DockSetupPanel.Visibility != Visibility.Visible;
        DockSetupPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        DockSetupButton.Content = show ? "Hide Dock setup" : "Set up your Dock";
        if (show) DockSetupPanel.BringIntoView();
    }

    private void OnDockKey(object sender, RoutedEventArgs e)
    {
        ShowPage("Keys");
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!Keys.IsVisible) return;
            _dockKeyButton.BringIntoView();
            if (_dockKeyButton.Focus())
                OnWheelShortcutClick(_dockKeyButton, new RoutedEventArgs(Button.ClickEvent));
        });
    }

    private void OnDockKeyToggle(object sender, RoutedEventArgs e)
    {
        _vm.DockShortcutEnabled = false;
        DockPageKeyButton.Focus();
    }

    private void RefreshDockPins()
    {
        _dockPinsHost.Children.Clear();
        var pins = _vm.DockPins;
        if (pins.Count == 0)
            _dockPinsHost.Children.Add(WorkflowText("No pins yet. Add an app, website, or folder to set up Dock.", "RowHint"));

        for (int i = 0; i < pins.Count; i++)
        {
            var pin = pins[i];
            var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            AddAction("Edit", () => EditDockPin(pin.Kind, pin));
            AddAction("↑", () => MoveDockPin(pin.Id, -1), i > 0, "Move up");
            AddAction("↓", () => MoveDockPin(pin.Id, 1), i < pins.Count - 1, "Move down");
            AddAction("Remove", () => _vm.SetDockPins(_vm.DockPins.Where(item => item.Id != pin.Id).ToArray()));
            AddWorkflowRow(_dockPinsHost, DockWindow.DockGlyph(pin.Kind), pin.Name, pin.Target, actions);

            void AddAction(string title, Action action, bool enabled = true, string? accessibleName = null)
            {
                var button = WorkflowButton(title);
                button.Margin = new Thickness(3, 0, 0, 0);
                button.Padding = new Thickness(8, 4, 8, 4);
                button.IsEnabled = enabled;
                AutomationProperties.SetName(button, $"{accessibleName ?? title} {pin.Name}");
                button.Click += (_, _) => action();
                actions.Children.Add(button);
            }
        }
    }

    private void MoveDockPin(Guid id, int offset)
    {
        var pins = _vm.DockPins.ToArray();
        int from = Array.FindIndex(pins, pin => pin.Id == id), to = from + offset;
        if (from < 0 || to < 0 || to >= pins.Length) return;
        (pins[from], pins[to]) = (pins[to], pins[from]);
        _vm.SetDockPins(pins);
    }

    private void EditDockPin(DockPinKind kind, DockPin? existing)
    {
        if (EditLaunchItem(this, kind, existing, _vm.DockPins, "Dock", "Save pin") is not { } saved) return;
        _vm.SetDockPins(existing is null ? [.. _vm.DockPins, saved]
            : _vm.DockPins.Select(pin => pin.Id == saved.Id ? saved : pin).ToArray());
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
            result = new DockPin(existing?.Id ?? Guid.NewGuid(), kind, title, address).Normalize();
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
