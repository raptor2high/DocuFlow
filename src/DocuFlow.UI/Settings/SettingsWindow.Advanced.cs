using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Win32;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private const string SyncOff = "Off. Choose a folder your PCs share through a cloud drive, a network folder, USB, or Syncthing.";
    private const string SettingsFileFilter = "DocuFlow settings (*.json)|*.json";

    private void BuildAdvancedPage()
    {
        var heading = WorkflowText("Advanced", "Orbit.Text.Subtitle");
        heading.Margin = new Thickness(2, 0, 0, 16);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        Advanced.Children.Add(heading);

        const string light = "Light mode for slower PCs";
        AddAdvancedRow("\uE945", light,
            "Planned. Give AI tools such as background removal, upscaling, and Magic Eraser less processor time so other apps stay responsive.",
            AdvancedSwitch(light), "Try this if AI tools make your PC slow or its fans run loudly.",
            "Tasks take longer and pause briefly between pictures.");

        const string gpu = "Use the graphics card for AI tools";
        AddAdvancedRow("\uE950", gpu,
            "Planned. A dedicated graphics card can speed up AI processing. Leave this off while gaming or running other graphics-heavy apps.",
            AdvancedSwitch(gpu), "Use the graphics card when it has room to take on extra work.",
            "Keep it off when a game or another demanding app needs the graphics card.");

        const string detection = "Extended drag detection";
        AddAdvancedRow("\uE962", detection,
            "Recognize drags from apps that use their own drag image. While on, DocuFlow watches mouse buttons system-wide.",
            AdvancedSwitch(detection, nameof(SettingsViewModel.ExtendedDragDetection)),
            "Try this if the wheel opens in File Explorer but misses drags from one particular app.",
            "This setting looks at mouse input. It does not record keystrokes or read file contents.");

        const string logging = "Detailed logging";
        AddAdvancedRow("\uE9F9", logging,
            "Include file names in the local log when troubleshooting.",
            AdvancedSwitch(logging, nameof(SettingsViewModel.DetailedLogging)),
            "Use this when a problem is hard to reproduce or someone helping you needs more detail.",
            "The logs are stored on this PC. Review them before sharing them yourself.");

        BuildAdvancedTransferRows();

        var logs = WorkflowButton("Logs");
        logs.Command = _vm.OpenLogsCommand;
        var settings = WorkflowButton("Settings file");
        settings.Command = _vm.OpenSettingsFileCommand;
        var path = AddAdvancedRow("\uE8B7", "Open data folders", "", AdvancedActions(logs, settings),
            "Use Logs to open the diagnostic folder, or Settings file to open the folder containing your settings.");
        path.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.LogsPath)));
        path.SetBinding(ToolTipProperty, new Binding(nameof(SettingsViewModel.LogsPath)));

        var reset = WorkflowButton("Reset");
        reset.Click += OnReset;
        AddAdvancedRow("\uE777", "Reset all settings", "Restore DocuFlow’s defaults. This keeps your files.",
            reset, "The reset asks for confirmation and returns app preferences to their default values.");

        const string usage = "Share anonymous usage stats";
        AddAdvancedRow("\uE9D9", usage,
            "Planned. Share basic app activity counts and the app version to help improve DocuFlow.",
            AdvancedSwitch(usage), "The planned option is for counts such as app launches.",
            "Files, file names, and log contents are outside the planned scope.");
    }

    private void BuildAdvancedTransferRows()
    {
        AddWorkflowSection(Advanced, "Same settings on every PC");
        var status = WorkflowText("", "RowHint");
        status.Margin = new Thickness(2, 2, 0, 6);
        status.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        void ShowStatus(string message)
        {
            status.Text = message;
            status.Visibility = Visibility.Visible;
        }

        var choose = WorkflowButton("Choose a folder…");
        var stop = WorkflowButton("Stop syncing");
        stop.Visibility = Visibility.Collapsed;
        var syncDescription = AddAdvancedRow("\uE895", "Sync with a folder", SyncOff, AdvancedActions(stop, choose),
            "Choose the same shared folder on each PC. OneDrive, Dropbox, Google Drive, a network folder, USB, and Syncthing are examples.",
            "Links to folders and apps are specific to each PC.");
        string? previewFolder = null;
        choose.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = "Choose a shared folder for the sync preview" };
            if (previewFolder is not null) dialog.InitialDirectory = previewFolder;
            if (dialog.ShowDialog(this) != true) return;
            previewFolder = dialog.FolderName;
            syncDescription.Text = $"Preview · {previewFolder}";
            choose.Content = "Change folder…";
            stop.Visibility = Visibility.Visible;
            ShowStatus("Folder selected for preview. Settings sync is planned.");
        };
        stop.Click += (_, _) =>
        {
            previewFolder = null;
            syncDescription.Text = SyncOff;
            choose.Content = "Choose a folder…";
            stop.Visibility = Visibility.Collapsed;
            choose.Focus();
            ShowStatus("Folder preview cleared.");
        };

        var copy = WorkflowButton("Copy code");
        var paste = WorkflowButton("Paste code");
        copy.Click += (_, _) => ShowStatus("Copying a settings code is planned.");
        paste.Click += (_, _) => ShowStatus("Pasting a settings code is planned.");
        AddAdvancedRow("\uE8C8", "Settings code",
            "Transfer your preferences as a short code when your PCs don’t share a folder.",
            AdvancedActions(copy, paste), "The code is meant for your own PCs. Copy it on one and paste it into Advanced on the other.",
            "Installed apps and local folder paths stay on the PC they belong to.");

        var export = WorkflowButton("Export…");
        export.Click += (_, _) =>
        {
            var dialog = new SaveFileDialog
            {
                Title = "Preview exporting DocuFlow settings", Filter = SettingsFileFilter,
                FileName = "DocuFlow settings.json", AddExtension = true, DefaultExt = ".json", OverwritePrompt = false,
            };
            if (dialog.ShowDialog(this) == true) ShowStatus("Export is planned. No settings file was saved.");
        };
        var import = WorkflowButton("Import…");
        import.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = "Preview importing DocuFlow settings", Filter = SettingsFileFilter };
            if (dialog.ShowDialog(this) == true) ShowStatus("Import is planned. Your settings are unchanged.");
        };
        AddAdvancedRow("\uE8AB", "Export or import a file",
            "Move preferences between PCs using a single settings file.",
            AdvancedActions(export, import), "Export will save a file you can keep or take to another PC.",
            "Import will read a settings file you already exported.");

        var restore = WorkflowButton("Restore…");
        restore.ContextMenu = new ContextMenu
        {
            PlacementTarget = restore, Placement = PlacementMode.Bottom,
            Items = { new MenuItem { Header = "No backups available in this preview", IsEnabled = false } },
        };
        restore.Click += (_, _) => restore.ContextMenu.IsOpen = true;
        AddAdvancedRow("\uE81C", "Settings backups", "Planned. Keep copies of your settings from updates and imports.",
            restore, "Restore will let you pick an earlier copy after an update or import.",
            "The planned workflow will also save a copy of your current preferences before restoring.");

        Advanced.Children.Add(status);
        var scope = WorkflowText("Planned for sharing between PCs: theme, wheel, shortcuts, and presets. Folders, Dock and Scenes apps, and purchase details stay on each PC.", "RowHint");
        scope.Margin = new Thickness(2, 0, 0, 16);
        Advanced.Children.Add(scope);
    }

    private TextBlock AddAdvancedRow(string glyph, string title, string description, FrameworkElement action, params string[] help)
    {
        var icon = WorkflowText(glyph, "RowGlyph");
        icon.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(action, Dock.Right);
        action.Margin = new Thickness(12, 0, 0, 0);
        action.VerticalAlignment = VerticalAlignment.Center;

        var helpButton = new Button { Style = (Style)FindResource("SettingHelpButton"), Tag = title };
        AutomationProperties.SetName(helpButton, $"About {title}");
        AutomationProperties.SetHelpText(helpButton, string.Join("\n", help));

        var label = WorkflowText(title, "Orbit.Text.BodyStrong");
        label.VerticalAlignment = VerticalAlignment.Center;
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new DockPanel();
        DockPanel.SetDock(helpButton, Dock.Right);
        titleRow.HorizontalAlignment = HorizontalAlignment.Left;
        titleRow.Children.Add(helpButton);
        titleRow.Children.Add(label);
        labels.Children.Add(titleRow);
        var detail = WorkflowText(description, "RowHint");
        detail.Margin = new Thickness(0, 3, 0, 0);
        labels.Children.Add(detail);

        var row = new DockPanel { Children = { icon, action, labels } };
        Advanced.Children.Add(WorkflowCard(row));
        return detail;
    }

    private CheckBox AdvancedSwitch(string title, string? property = null)
    {
        var toggle = KeyToggle(title, planned: property is null);
        if (property is not null)
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(property) { Mode = BindingMode.TwoWay });
        return toggle;
    }

    private static StackPanel AdvancedActions(Button first, Button second)
    {
        first.Margin = new Thickness(0, 0, 8, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { first, second } };
    }
}
