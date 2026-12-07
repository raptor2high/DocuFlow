using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DocuFlow.Infrastructure;
using Microsoft.Win32;
using ForegroundApps = DocuFlow.Windows.Shell.ForegroundApps;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private StackPanel _sleepAppsList = null!;
    private TextBlock _sleepAppsStatus = null!;

    private void AddSleepAppSettings()
    {
        AddKeysSection("SLEEP IN THESE APPS");
        Keys.Children.Add(WorkflowText("While a listed app is in focus, DocuFlow’s keys and mouse buttons go to that app. The drag trigger, Peek and screen corners also pause. DocuFlow resumes when you switch away.", "RowHint"));
        _sleepAppsList = new StackPanel();
        Keys.Children.Add(_sleepAppsList);
        var addApp = WorkflowButton("Add an app");
        addApp.HorizontalAlignment = HorizontalAlignment.Left;
        addApp.Margin = new Thickness(0, 10, 0, 0);
        addApp.Click += OnAddSleepApp;
        Keys.Children.Add(addApp);
        _sleepAppsStatus = WorkflowText("", "RowHint");
        AutomationProperties.SetLiveSetting(_sleepAppsStatus, AutomationLiveSetting.Polite);
        Keys.Children.Add(_sleepAppsStatus);
        RefreshSleepApps();
    }

    private void RefreshSleepApps()
    {
        _sleepAppsList.Children.Clear();
        foreach (var app in _vm.SleepApps)
        {
            var row = new DockPanel();
            var remove = WorkflowButton("Remove");
            AutomationProperties.SetName(remove, $"Remove {app.Name}");
            DockPanel.SetDock(remove, Dock.Right);
            remove.Margin = new Thickness(12, 0, 0, 0);
            remove.Click += (_, _) =>
            {
                _vm.RemoveSleepApp(app);
                _sleepAppsStatus.Text = $"{app.Name} removed.";
            };
            row.Children.Add(remove);
            row.Children.Add(SleepAppLabel(app));
            var card = WorkflowCard(row);
            card.Margin = new Thickness(0, 8, 0, 0);
            _sleepAppsList.Children.Add(card);
        }
    }

    private async void OnAddSleepApp(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Top, MaxHeight = 360 };
        menu.SetResourceReference(BackgroundProperty, "Orbit.Surface");
        menu.SetResourceReference(ForegroundProperty, "Orbit.TextPrimary");
        var heading = new MenuItem { Header = "Open right now", IsEnabled = false };
        var status = new MenuItem { Header = "Looking for open apps…", IsEnabled = false };
        var browse = new MenuItem { Header = "Browse for a program…" };
        browse.Click += (_, _) => Dispatcher.BeginInvoke(BrowseSleepApp);
        menu.Items.Add(heading);
        menu.Items.Add(status);
        menu.Items.Add(new Separator());
        menu.Items.Add(browse);
        _sleepAppsStatus.Text = "";
        button.ContextMenu = menu;
        menu.Closed += (_, _) => { if (button.ContextMenu == menu) button.ClearValue(ContextMenuProperty); };
        menu.IsOpen = true;

        AppSleepRule[] open;
        try
        {
            open = await Task.Run(() => ForegroundApps.OpenWindows()
                .Select(app => new AppSleepRule(AppCatalog.NameOf(app.Executable), app.Executable, app.PackageId))
                .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray()).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (menu.IsOpen) status.Header = "Couldn’t find open apps. You can still browse.";
            });
            return;
        }
        await Dispatcher.InvokeAsync(() => PopulateSleepAppMenu(menu, status, open));
    }

    private void PopulateSleepAppMenu(ContextMenu menu, MenuItem status, IReadOnlyList<AppSleepRule> open)
    {
        if (!menu.IsOpen) return;
        menu.Items.Remove(status);
        int index = 1;
        foreach (var app in open)
        {
            var item = new MenuItem { Header = SleepAppLabel(app), IsEnabled = !_vm.IsSleepAppListed(app) };
            AutomationProperties.SetName(item, app.Name);
            item.Click += (_, _) => AddSleepApp(app);
            menu.Items.Insert(index++, item);
        }
        if (index == 1) menu.Items.Insert(1, new MenuItem { Header = "No other apps open", IsEnabled = false });
    }

    private FrameworkElement SleepAppLabel(AppSleepRule app)
    {
        var label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, ToolTip = app.Executable };
        var icon = IconFor(AppCatalog.IconOf(app.Executable), "\uE7F4", 18);
        icon.Margin = new Thickness(0, 0, 8, 0);
        label.Children.Add(icon);
        label.Children.Add(WorkflowText(app.Name, "Orbit.Text.BodyStrong"));
        return label;
    }

    private void BrowseSleepApp()
    {
        var dialog = new OpenFileDialog { Title = "Choose an app", Filter = "Programs (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        string path = dialog.FileName;
        if (!string.Equals(System.IO.Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            _sleepAppsStatus.Text = "Choose a program ending in .exe.";
            return;
        }
        AddSleepApp(new(AppCatalog.NameOf(path), path));
    }

    private void AddSleepApp(AppSleepRule app)
    {
        if (string.Equals(app.Executable, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
        {
            _sleepAppsStatus.Text = "Choose another app.";
            return;
        }
        _sleepAppsStatus.Text = _vm.AddSleepApp(app) ? $"{app.Name} added." : $"{app.Name} is already on the list.";
    }
}
