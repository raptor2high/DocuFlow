using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using DocuFlow.Infrastructure;
using DocuFlow.Windows.Shell;
using Microsoft.Win32;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private sealed record CornerChoice(CornerAction Action, string Label);
    private static readonly CornerChoice[] CornerChoices =
    [
        new(CornerAction.Nothing, "Nothing"),
        new(CornerAction.OneDrive, "Copy to OneDrive"),
        new(CornerAction.RemovableDrive, "Copy to a USB stick"),
        new(CornerAction.Folder, "A folder you pick…"),
        new(CornerAction.Print, "Print"),
        new(CornerAction.Share, "Share"),
    ];

    private void BuildScreenCornersPage()
    {
        ScreenCorners.Children.Clear();
        AddWorkflowHeader(ScreenCorners, "Screen corners", "Drag files to a screen corner to copy or move them, or open Print or Share.");
        ScreenCorners.Children.Add(new LoopingDemo("Screen corners", "screen-corners-preview.mp4", 1128, 560, maxWidth: 650)
        {
            Margin = new Thickness(0, 0, 0, 22),
        });

        AddWorkflowRow(ScreenCorners, "\uE740", "Screen corners",
            "Assigned corners appear when you drag a file near them.", CornerToggle("Screen corners", nameof(SettingsViewModel.ScreenCornersEnabled)));
        AddWorkflowSection(ScreenCorners, "Your corners");
        var cards = new UniformGrid { Columns = 2 };
        var oneDrive = CornerDestinations.OneDriveFolder();
        foreach (var corner in Enum.GetValues<ScreenCorner>())
        {
            var card = WorkflowCard(new StackPanel());
            card.Margin = new Thickness(0, 0, 8, 8);
            cards.Children.Add(card);
            FillCornerCard(card, corner, oneDrive);
        }
        ScreenCorners.Children.Add(cards);

        var hint = WorkflowText("Copies get a new name if one is taken. Use Undo on the result card when the destination supports the Recycle Bin. The bottom corners start unassigned to keep the taskbar clear.", "RowHint");
        hint.Margin = new Thickness(2, 7, 0, 6);
        ScreenCorners.Children.Add(hint);

        AddWorkflowSection(ScreenCorners, "Open an app from a corner");
        var launchHint = AddWorkflowRow(ScreenCorners, "\uE8A7", "Corner app", "",
            CornerToggle("Corner app", nameof(SettingsViewModel.CornerAppEnabled)));
        var change = WorkflowButton("Change");
        AutomationProperties.SetName(change, "Change the corner app or folder");
        var targetName = new TextBlock { Style = (Style)FindResource("Orbit.Text.BodyStrong"), TextWrapping = TextWrapping.Wrap };
        var targetPath = WorkflowText("", "RowHint");
        var targetLabels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        targetLabels.Children.Add(targetName);
        targetLabels.Children.Add(targetPath);
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(change, Dock.Right);
        row.Children.Add(change);
        row.Children.Add(targetLabels);
        ScreenCorners.Children.Add(WorkflowCard(row));

        void RefreshTarget()
        {
            var target = _vm.CornerApp;
            launchHint.Text = $"Move the pointer into the bottom-right corner above the taskbar, then click Open {target.Name}.";
            targetName.Text = $"Opens {target.Name}";
            targetPath.Text = target.IsFolder ? target.Target : "Choose any installed app or a folder.";
        }
        RefreshTarget();
        change.Click += (_, _) =>
        {
            if (ChooseCornerApp() is not { } target) return;
            _vm.SetCornerApp(target);
            RefreshTarget();
        };
    }

    private CheckBox CornerToggle(string label, string property)
    {
        var toggle = KeyToggle(label, planned: false);
        toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(property) { Mode = BindingMode.TwoWay });
        return toggle;
    }

    private void FillCornerCard(Border card, ScreenCorner corner, string? oneDrive)
    {
        var content = (StackPanel)card.Child;
        content.Children.Clear();
        var assignment = _vm.AssignmentFor(corner);
        string title = corner switch
        {
            ScreenCorner.TopLeft => "Top left",
            ScreenCorner.TopRight => "Top right",
            ScreenCorner.BottomLeft => "Bottom left",
            _ => "Bottom right",
        };
        content.Children.Add(WorkflowText(title, "Orbit.Text.BodyStrong"));

        var choices = new ComboBox
        {
            ItemsSource = CornerChoices,
            DisplayMemberPath = nameof(CornerChoice.Label),
            SelectedIndex = Array.FindIndex(CornerChoices, choice => choice.Action == assignment.Action),
            MinHeight = 32,
            Margin = new Thickness(0, 7, 0, 0),
        };
        AutomationProperties.SetName(choices, $"{title} action");
        content.Children.Add(choices);
        bool reverting = false;
        choices.SelectionChanged += (_, _) =>
        {
            if (reverting || choices.SelectedIndex < 0) return;
            var action = CornerChoices[choices.SelectedIndex].Action;
            if (action == assignment.Action) return;
            if (action == CornerAction.Folder)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (PickCornerFolder(title, null) is { } path) Save(new(action, path));
                    else
                    {
                        reverting = true;
                        choices.SelectedIndex = Array.FindIndex(CornerChoices, c => c.Action == assignment.Action);
                        reverting = false;
                    }
                });
            }
            else Save(new(action));
        };

        string? help = assignment.Action switch
        {
            CornerAction.OneDrive => oneDrive ?? "Set up OneDrive to use this corner.",
            CornerAction.RemovableDrive => "Copies to a connected USB stick or memory card.",
            CornerAction.Folder => assignment.Folder,
            CornerAction.Print => "Opens the print dialog for photos and PDFs.",
            CornerAction.Share => "Opens the Windows sharing panel.",
            _ => null,
        };
        if (help is not null)
        {
            var detail = WorkflowText(help, "RowHint");
            detail.Margin = new Thickness(0, 6, 0, 0);
            content.Children.Add(detail);
        }

        if (assignment.Action == CornerAction.Folder)
        {
            var move = new CheckBox
            {
                Content = WorkflowText("Move files instead of copying", "RowHint"),
                IsChecked = assignment.Move,
                Margin = new Thickness(0, 8, 0, 0),
            };
            AutomationProperties.SetName(move, $"Move files instead of copying from {title}");
            move.Click += (_, _) =>
            {
                assignment = assignment with { Move = move.IsChecked == true };
                _vm.SetCornerAssignment(corner, assignment);
            };
            var change = WorkflowButton("Change folder");
            change.HorizontalAlignment = HorizontalAlignment.Left;
            change.Margin = new Thickness(0, 8, 0, 0);
            change.Click += (_, _) =>
            {
                if (PickCornerFolder(title, assignment.Folder) is { } path) Save(assignment with { Folder = path });
            };
            content.Children.Add(move);
            content.Children.Add(change);
        }

        void Save(CornerAssignment next)
        {
            _vm.SetCornerAssignment(corner, next);
            FillCornerCard(card, corner, oneDrive);
            ((FrameworkElement)((StackPanel)card.Child).Children[1]).Focus();
        }
    }

    private string? PickCornerFolder(string title, string? current)
    {
        var dialog = new OpenFolderDialog { Title = $"Choose the destination for the {title.ToLowerInvariant()} corner" };
        if (Directory.Exists(current)) dialog.InitialDirectory = current;
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    private CornerLaunchTarget? ChooseCornerApp()
    {
        var body = new StackPanel { Margin = new Thickness(20) };
        var dialog = new Window
        {
            Owner = this, Title = "Choose a corner app or folder", ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = 490, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, Content = body,
        };
        dialog.SetResourceReference(BackgroundProperty, "Orbit.Surface");
        var all = InstalledCornerApps().Prepend(CornerLaunchTarget.Default)
            .DistinctBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var search = new TextBox { Margin = new Thickness(0, 4, 0, 8), MinHeight = 28 };
        AutomationProperties.SetName(search, "Search installed apps");
        body.Children.Add(WorkflowText("Search installed apps", "RowTitle"));
        body.Children.Add(search);
        var apps = new ListBox { ItemsSource = all, DisplayMemberPath = nameof(CornerLaunchTarget.Name), Height = 210 };
        AutomationProperties.SetName(apps, "Installed apps");
        body.Children.Add(apps);

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var browse = WorkflowButton("Browse for an app");
        var folder = WorkflowButton("Choose a folder");
        var select = WorkflowButton("Use selected app");
        var cancel = WorkflowButton("Cancel");
        cancel.IsCancel = true;
        select.IsDefault = true;
        select.IsEnabled = false;
        foreach (var button in new[] { browse, folder, select, cancel })
        {
            button.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(button);
        }
        body.Children.Add(buttons);
        search.TextChanged += (_, _) =>
            apps.ItemsSource = all.Where(app => app.Name.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
        apps.SelectionChanged += (_, _) => select.IsEnabled = apps.SelectedItem is CornerLaunchTarget;

        CornerLaunchTarget? result = null;
        void Choose(CornerLaunchTarget app)
        {
            if ((result = app.Normalize()) is not null) dialog.DialogResult = true;
        }
        select.Click += (_, _) => { if (apps.SelectedItem is CornerLaunchTarget app) Choose(app); };
        browse.Click += (_, _) =>
        {
            if (BrowseDockTarget(dialog, DockPinKind.App) is { } path) Choose(new(AppCatalog.NameOf(path), path));
        };
        folder.Click += (_, _) =>
        {
            if (BrowseDockTarget(dialog, DockPinKind.Folder) is not { } path) return;
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            Choose(new(name.Length > 0 ? name : path, path, IsFolder: true));
        };
        dialog.Loaded += (_, _) => search.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }

    private static IReadOnlyList<CornerLaunchTarget> InstalledCornerApps()
    {
        if (Type.GetTypeFromProgID("Shell.Application") is not { } shellType) return [];
        var apps = new List<CornerLaunchTarget>();
        try
        {
            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell?.NameSpace("shell:AppsFolder") is not { } folder) return apps;
            foreach (dynamic item in folder.Items())
            {
                if (item.Name is not string name || item.Path is not string path || path.Length == 0) continue;
                var target = new CornerLaunchTarget(name, path, IsAppId: !Path.IsPathFullyQualified(path)).Normalize();
                if (target is not null) apps.Add(target);
            }
        }
        catch (COMException ex) { DocuFlow.Infrastructure.Log.Warn($"Corner app catalog unavailable: {ex.Message}"); }
        return apps;
    }
}
