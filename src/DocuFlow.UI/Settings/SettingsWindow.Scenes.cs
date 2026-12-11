using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Launchers;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private DockWheelView _scenesWheel = null!;
    private StackPanel _sceneDetails = null!;
    private WrapPanel _sceneActions = null!;
    private TextBlock _sceneProblem = null!;
    private Guid? _selectedScene;

    private void BuildScenesPage()
    {
        ScenesPreviewSlot.Child = new LoopingDemo("Scenes", "scenes-preview.mp4", 620, 360, maxWidth: 620);
        AttachShortcutMousePicker(ScenesPageKeyButton);
        ScenesPageKeyButton.PreviewKeyDown += OnWheelShortcutKey;
        ScenesPageKeyButton.LostKeyboardFocus += OnWheelShortcutLostFocus;
        Deactivated += (_, _) => StopSceneCapture();
        _scenesWheel = new DockWheelView { MaxWidth = 380, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        _scenesWheel.ItemClicked += pin =>
        {
            _selectedScene = pin.Id;
            _scenesWheel.Highlight(pin.Id);
            DrawSceneDetails();
        };
        _scenesWheel.MoveRequested += MoveScene;
        _sceneDetails = new StackPanel();
        var layout = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });
        layout.Children.Add(_scenesWheel);
        var details = WorkflowCard(_sceneDetails);
        details.Margin = new Thickness(0, 10, 0, 0);
        details.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(details, 1);
        layout.Children.Add(details);
        ScenesSetupPanel.Children.Add(layout);
        _sceneActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        ScenesSetupPanel.Children.Add(_sceneActions);
        _sceneProblem = SceneProblem();
        ScenesSetupPanel.Children.Add(_sceneProblem);
        RefreshScenes();
    }

    private void OnScenesSetup(object sender, RoutedEventArgs e) => StartSceneWizard();

    private void RefreshScenePageState()
    {
        bool configuring = _sceneStep >= 0;
        ScenesWizardPanel.Visibility = configuring ? Visibility.Visible : Visibility.Collapsed;
        ScenesOverview.Visibility = !configuring && _vm.SavedScenes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ScenesSetupPanel.Visibility = !configuring && _vm.SavedScenes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ScenesKeyCard.Visibility = configuring ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshScenes()
    {
        var saved = _vm.SavedScenes;
        if (!saved.Any(scene => scene.Id == _selectedScene)) _selectedScene = saved.FirstOrDefault()?.Id;
        _scenesWheel.SetScenes(saved, _selectedScene);
        DrawSceneDetails();
        _sceneActions.Children.Clear();
        if (saved.Count > 0)
        {
            _sceneActions.Children.Add(DockAction("+ New Scene", () => StartSceneWizard()));
            _sceneActions.Children.Add(DockAction("Set it up again", () => StartSceneWizard(SelectedScene, reset: true)));
            _sceneActions.Children.Add(DockAction(saved.Count == 1 ? "Remove Scene" : "Remove all Scenes", () => RemoveScenes(null)));
            var open = DockAction("Open Scenes wheel", _vm.OpenScenesPicker);
            open.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenScenes)));
            _sceneActions.Children.Add(open);
        }
        RefreshScenePageState();
    }

    private WorkspaceScene? SelectedScene => _vm.SavedScenes.FirstOrDefault(scene => scene.Id == _selectedScene);

    private void DrawSceneDetails()
    {
        _sceneDetails.Children.Clear();
        if (SelectedScene is not { } scene) return;
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var icon = DockWheelView.SceneIcon(scene.Purpose, 23);
        icon.Margin = new Thickness(0, 0, 10, 0);
        title.Children.Add(icon);
        var header = new StackPanel();
        header.Children.Add(WorkflowText(scene.Name, "Orbit.Text.Subtitle"));
        header.Children.Add(WorkflowText($"Opens {scene.Items.Length}  ·  Closes {scene.CloseApps.Length}", "Orbit.Text.Caption"));
        title.Children.Add(header);
        _sceneDetails.Children.Add(title);

        if (scene.CloseApps.Length > 0) AddItems("CLOSES FIRST", scene.CloseApps);
        if (scene.BestPerformance) _sceneDetails.Children.Add(WorkflowText("Best performance", "Orbit.Text.Body"));
        if (scene.Items.Length > 0) AddItems(scene.CloseApps.Length > 0 ? "THEN OPENS" : "OPENS", scene.Items);
        if (scene.OpenGameBar) _sceneDetails.Children.Add(WorkflowText("Opens Xbox Game Bar", "Orbit.Text.Body"));

        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        _sceneDetails.Children.Add(actions);
        var run = DockAction("Try it now", () => TryScene(scene.Id));
        run.Style = (Style)FindResource("Orbit.Button.Accent");
        run.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenScenes)));
        actions.Children.Add(run);
        actions.Children.Add(DockAction("Edit", () => StartSceneWizard(scene)));
        actions.Children.Add(DockAction("Remove", () => RemoveScenes(scene)));
        if (_vm.SavedScenes.Count > 1)
        {
            int index = _vm.SavedScenes.ToList().FindIndex(item => item.Id == scene.Id);
            var earlier = DockAction("Move earlier", () => MoveScene(scene.Id, _vm.SavedScenes[index - 1].Id));
            earlier.IsEnabled = index > 0;
            actions.Children.Add(earlier);
            var later = DockAction("Move later", () => MoveScene(scene.Id, _vm.SavedScenes[index + 1].Id));
            later.IsEnabled = index < _vm.SavedScenes.Count - 1;
            actions.Children.Add(later);
        }

        void AddItems(string label, IEnumerable<DockPin> pins)
        {
            var heading = WorkflowText(label, "Orbit.Text.Caption");
            heading.Margin = new Thickness(0, 7, 0, 4);
            _sceneDetails.Children.Add(heading);
            var items = new WrapPanel();
            foreach (var pin in pins)
            {
                var chip = SceneItemLabel(pin);
                chip.Margin = new Thickness(0, 0, 12, 5);
                items.Children.Add(chip);
            }
            _sceneDetails.Children.Add(items);
        }
    }

    private void TryScene(Guid id)
    {
        if (!_vm.CanOpenScenes) return;
        if (_sceneStep == 5) FinishSceneWizard();
        WindowState = WindowState.Minimized;
        _vm.RunScene(id);
    }

    private void MoveScene(Guid from, Guid to)
    {
        var scenes = _vm.SavedScenes.ToList();
        int original = scenes.FindIndex(scene => scene.Id == from), destination = scenes.FindIndex(scene => scene.Id == to);
        if (original < 0 || destination < 0 || original == destination) return;
        var scene = scenes[original];
        scenes.RemoveAt(original);
        scenes.Insert(destination, scene);
        _selectedScene = from;
        _sceneProblem.Text = _vm.SaveScenesSetup(scenes.ToArray()) ?? "";
    }

    private void RemoveScenes(WorkspaceScene? scene)
    {
        string subject = scene is not null ? $"“{scene.Name}”" : _vm.SavedScenes.Count == 1 ? "this scene" : "all saved scenes";
        if (MessageBox.Show(this, $"Remove {subject}?", "DocuFlow Scenes", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var remaining = scene is null ? [] : _vm.SavedScenes.Where(item => item.Id != scene.Id).ToArray();
        _sceneProblem.Text = _vm.SaveScenesSetup(remaining) ?? "";
    }

    private TextBlock SceneProblem()
    {
        var problem = WorkflowText("", "Orbit.Text.Caption");
        problem.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Polite);
        return problem;
    }

    private StackPanel SceneItemLabel(DockPin pin)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = DockWheelView.PinIcon(pin, 18);
        icon.Margin = new Thickness(0, 0, 6, 0);
        content.Children.Add(icon);
        content.Children.Add(new TextBlock
        {
            Text = pin.Name, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 180,
        });
        return content;
    }
}
