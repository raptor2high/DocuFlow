using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Launchers;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private StackPanel _scenesHost = null!;

    private void BuildScenesPage()
    {
        ScenesPreviewSlot.Child = new LoopingDemo("Scenes", "scenes-preview.mp4", 620, 360, maxWidth: 620);

        var picker = WorkflowButton("Open scene picker");
        picker.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenScenes)));
        picker.Click += (_, _) => _vm.OpenScenesPicker();
        AddWorkflowRow(ScenesSetupPanel, "\uE7FC", "Choose a scene", "", picker)
            .SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.ScenesShortcutStatus)));
        var add = WorkflowButton("New scene");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(0, 4, 0, 12);
        add.Click += (_, _) => EditScene(null);
        ScenesSetupPanel.Children.Add(add);
        _scenesHost = new StackPanel();
        ScenesSetupPanel.Children.Add(_scenesHost);
        RefreshScenes();
    }

    private void OnScenesSetup(object sender, RoutedEventArgs e)
    {
        if (_vm.SavedScenes.Count == 0)
        {
            EditScene(null);
            if (_vm.SavedScenes.Count == 0) return;
        }

        bool show = ScenesSetupPanel.Visibility != Visibility.Visible;
        ScenesSetupPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        RefreshScenesSetupLabel();
        if (show) ScenesSetupPanel.BringIntoView();
    }

    private void OnScenesKey(object sender, RoutedEventArgs e) => OpenLauncherKeyEditor(_scenesKeyButton);

    private void OnScenesKeyToggle(object sender, RoutedEventArgs e)
    {
        _vm.ScenesShortcutEnabled = false;
        ScenesPageKeyButton.Focus();
    }

    private void RefreshScenesSetupLabel() => ScenesSetupButton.Content = ScenesSetupPanel.Visibility == Visibility.Visible
        ? "Hide scene setup" : _vm.SavedScenes.Count == 0 ? "Create your first Scene" : "Manage Scenes";

    private void RefreshScenes()
    {
        _scenesHost.Children.Clear();
        var saved = _vm.SavedScenes;
        if (saved.Count == 0)
            ScenesSetupPanel.Visibility = Visibility.Collapsed;
        RefreshScenesSetupLabel();
        for (int index = 0; index < saved.Count; index++)
        {
            var scene = saved[index];
            var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var run = AddSceneAction(actions, "Run", $"Run {scene.Name}", () => _vm.RunScene(scene.Id));
            run.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenScenes)));
            AddSceneAction(actions, "Edit", $"Edit {scene.Name}", () => EditScene(scene));
            AddSceneAction(actions, "↑", $"Move up {scene.Name}", () => MoveScene(scene.Id, -1), index > 0);
            AddSceneAction(actions, "↓", $"Move down {scene.Name}", () => MoveScene(scene.Id, 1), index < saved.Count - 1);
            AddSceneAction(actions, "Remove", $"Remove {scene.Name}", () => _vm.SetScenes(_vm.SavedScenes.Where(item => item.Id != scene.Id).ToArray()));
            AddWorkflowRow(_scenesHost, "\uE7FC", scene.Name, string.Join(", ", scene.Items.Select(item => item.Name)), actions);
        }
    }

    private Button AddSceneAction(Panel panel, string title, string name, Action action, bool enabled = true)
    {
        var button = WorkflowButton(title);
        button.Margin = new Thickness(3, 0, 0, 0);
        button.Padding = new Thickness(8, 4, 8, 4);
        button.IsEnabled = enabled;
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        panel.Children.Add(button);
        return button;
    }

    private void MoveScene(Guid id, int offset)
    {
        var scenes = _vm.SavedScenes.ToArray();
        int index = Array.FindIndex(scenes, scene => scene.Id == id), next = index + offset;
        if (index < 0 || next < 0 || next >= scenes.Length) return;
        (scenes[index], scenes[next]) = (scenes[next], scenes[index]);
        _vm.SetScenes(scenes);
    }

    private void EditScene(WorkspaceScene? existing)
    {
        List<DockPin> entries = existing?.Items.ToList() ?? [];
        var body = new DockPanel { Margin = new Thickness(18) };
        var dialog = new Window
        {
            Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Title = existing is null ? "New scene" : "Edit scene", Width = 620, Height = 475, MinWidth = 445, MinHeight = 350,
            Content = body,
        };
        dialog.SetResourceReference(BackgroundProperty, "Orbit.Surface");
        var header = new StackPanel();
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);
        var name = new TextBox { Text = existing?.Name ?? "", MaxLength = 80, Margin = new Thickness(0, 4, 0, 10) };
        AutomationProperties.SetName(name, "Scene name");
        header.Children.Add(WorkflowText("Scene name", "RowTitle"));
        header.Children.Add(name);
        var list = new StackPanel();
        var warning = WorkflowText("", "RowHint");
        var add = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var kind in new[] { DockPinKind.App, DockPinKind.Website, DockPinKind.Folder })
            AddSceneAction(add, $"Add {kind.ToString().ToLowerInvariant()}", $"Add {kind} to scene", () => EditItem(kind, null));
        header.Children.Add(add);

        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);
        warning.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        footer.Children.Add(warning);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var cancel = WorkflowButton("Cancel");
        cancel.IsCancel = true;
        buttons.Children.Add(cancel);
        WorkspaceScene? result = null;
        AddSceneAction(buttons, "Save scene", "Save scene", () =>
        {
            string title = name.Text.Trim();
            if (title.Length == 0) { warning.Text = "Give the scene a name."; name.Focus(); return; }
            if (entries.Count == 0) { warning.Text = "Add at least one item to the scene."; return; }
            if (_vm.SavedScenes.Any(scene => scene.Id != existing?.Id && title.Equals(scene.Name, StringComparison.OrdinalIgnoreCase)))
            {
                warning.Text = "A scene already has this name.";
                name.Focus();
                return;
            }
            result = new WorkspaceScene(existing?.Id ?? Guid.NewGuid(), title, entries.ToArray());
            dialog.DialogResult = true;
        }).IsDefault = true;
        footer.Children.Add(buttons);

        body.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        RenderItems();
        dialog.Loaded += (_, _) => name.Focus();
        if (dialog.ShowDialog() == true && result is { } saved)
            _vm.SetScenes(existing is null ? [.. _vm.SavedScenes, saved]
                : _vm.SavedScenes.Select(scene => scene.Id == saved.Id ? saved : scene).ToArray());

        void RenderItems()
        {
            list.Children.Clear();
            if (entries.Count == 0)
                list.Children.Add(WorkflowText("Choose the items this scene opens.", "RowHint"));
            for (int index = 0; index < entries.Count; index++)
            {
                int position = index;
                var item = entries[position];
                var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                AddSceneAction(actions, "Edit", $"Edit {item.Name}", () => EditItem(item.Kind, position));
                AddSceneAction(actions, "↑", $"Move up {item.Name}", () => MoveItem(position, -1), position > 0);
                AddSceneAction(actions, "↓", $"Move down {item.Name}", () => MoveItem(position, 1), position < entries.Count - 1);
                AddSceneAction(actions, "Remove", $"Remove {item.Name}", () => { entries.RemoveAt(position); RenderItems(); });
                AddWorkflowRow(list, DockWindow.DockGlyph(item.Kind), item.Name, item.Target, actions);
            }
        }

        void EditItem(DockPinKind kind, int? position)
        {
            if (EditLaunchItem(dialog, kind, position is { } index ? entries[index] : null, entries, "scene", "Save item") is not { } savedItem) return;
            if (position is { } replace) entries[replace] = savedItem;
            else entries.Add(savedItem);
            warning.Text = "";
            RenderItems();
        }

        void MoveItem(int index, int offset)
        {
            int next = index + offset;
            (entries[index], entries[next]) = (entries[next], entries[index]);
            RenderItems();
        }
    }
}
