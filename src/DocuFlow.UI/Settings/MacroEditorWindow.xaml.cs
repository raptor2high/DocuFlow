using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;

namespace DocuFlow.UI.Settings;

internal partial class MacroEditorWindow : Window
{
    private readonly ShortcutMacro? _original;
    private readonly IReadOnlyList<MacroStepOption> _options;
    private readonly Func<ShortcutMacro, string?> _save;
    private readonly Action<Guid> _delete;
    private readonly ObservableCollection<MacroStepOption> _steps = [];
    private string? _combo;
    private bool _recording;

    public MacroEditorWindow(ShortcutMacro? original, IReadOnlyList<MacroStepOption> options, Func<ShortcutMacro, string?> save,
        Action<Guid> delete)
    {
        _original = original;
        _options = options;
        _save = save;
        _delete = delete;
        InitializeComponent();
        WindowBackdrop.Attach(this);
        if (original is not null)
        {
            Title = "Edit shortcut";
            MacroName.Text = original.Name;
            _combo = original.Shortcut;
            foreach (string id in original.StepIds)
                _steps.Add(options.FirstOrDefault(option => option.Id == id) ?? new(id, $"Unavailable step · {id}"));
        }
        EnabledBox.IsChecked = original?.Enabled ?? true;
        DeleteButton.Visibility = original is null ? Visibility.Collapsed : Visibility.Visible;
        SelectedSteps.ItemsSource = _steps;
        AvailableSteps.ItemsSource = options;
        RefreshKey();
        RefreshStepButtons();
        Loaded += (_, _) => MacroName.Focus();
    }

    private void OnSearchSteps(object sender, TextChangedEventArgs e)
    {
        if (AvailableSteps is null) return;
        string term = SearchSteps.Text.Trim();
        AvailableSteps.ItemsSource = _options.Where(option => option.Label.Contains(term, StringComparison.CurrentCultureIgnoreCase));
    }

    private void OnAddStep(object sender, RoutedEventArgs e) => AddSelectedStep();

    private void OnStepDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origin && ItemsControl.ContainerFromElement(AvailableSteps, origin) is ListBoxItem)
            AddSelectedStep();
    }

    private void AddSelectedStep()
    {
        if (AvailableSteps.SelectedItem is not MacroStepOption option) return;
        _steps.Add(option);
        SelectStep(_steps.Count - 1);
        ShowProblem(null);
    }

    private void OnStepSelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshStepButtons();

    private void RefreshStepButtons()
    {
        if (RemoveStep is null || AvailableSteps is null || SelectedSteps is null) return;
        AddStep.IsEnabled = AvailableSteps.SelectedIndex >= 0;
        int index = SelectedSteps.SelectedIndex;
        Earlier.IsEnabled = index > 0;
        Later.IsEnabled = index >= 0 && index < _steps.Count - 1;
        RemoveStep.IsEnabled = index >= 0;
    }

    private void OnEarlier(object sender, RoutedEventArgs e) => MoveStep(-1);
    private void OnLater(object sender, RoutedEventArgs e) => MoveStep(1);

    private void MoveStep(int offset)
    {
        int from = SelectedSteps.SelectedIndex;
        int to = from + offset;
        if (from < 0 || to < 0 || to >= _steps.Count) return;
        _steps.Move(from, to);
        SelectStep(to);
    }

    private void OnRemoveStep(object sender, RoutedEventArgs e)
    {
        int index = SelectedSteps.SelectedIndex;
        if (index < 0) return;
        _steps.RemoveAt(index);
        SelectStep(Math.Min(index, _steps.Count - 1));
    }

    private void SelectStep(int index)
    {
        SelectedSteps.SelectedIndex = index;
        if (index >= 0) SelectedSteps.ScrollIntoView(SelectedSteps.SelectedItem);
        RefreshStepButtons();
    }

    private void OnRecord(object sender, RoutedEventArgs e)
    {
        _recording = !_recording;
        RefreshKey();
        ShowProblem(null);
        if (_recording) RecordKey.Focus();
    }

    private void OnRecordLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _recording = false;
        RefreshKey();
    }

    private void OnRecordKey(object sender, KeyEventArgs e)
    {
        if (!_recording) return;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab) return;
        e.Handled = true;
        if (key == Key.Escape)
        {
            _recording = false;
            RefreshKey();
            ShowProblem(null);
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;
        CaptureHotkey(KeyCombo.Format(ShortcutInput.HeldModifiers(), (uint)KeyInterop.VirtualKeyFromKey(key)));
    }

    public bool CaptureHotkey(string combo)
    {
        if (!_recording || !IsActive || !RecordKey.IsKeyboardFocusWithin) return false;
        if (ShortcutMacro.NormalizeShortcut(combo) is not { } accepted)
        {
            ShowProblem("Use Ctrl plus Alt or Shift with a letter, number, F-key or Space. F13–F24 also work on their own.");
            return true;
        }
        _combo = accepted;
        _recording = false;
        RefreshKey();
        ShowProblem(null);
        return true;
    }

    private void RefreshKey() =>
        RecordKey.Content = _recording ? "Press your keys…" : _combo is null ? "Record shortcut" : KeyCombo.Display(_combo);

    private void ShowProblem(string? problem)
    {
        Problem.Text = problem ?? "";
        Problem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(MacroName.Text))
        {
            ShowProblem("Give this shortcut a name.");
            MacroName.Focus();
            return;
        }
        var macro = new ShortcutMacro(_original?.Id ?? Guid.NewGuid(), MacroName.Text, _combo ?? "",
            _steps.Select(step => step.Id).ToArray(), EnabledBox.IsChecked == true);
        if (_save(macro) is { } problem) ShowProblem(problem);
        else DialogResult = true;
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_original is not { } macro || MessageBox.Show(this, $"Delete “{macro.Name}”?", "Delete shortcut",
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        _delete(macro.Id);
        DialogResult = true;
    }
}
