using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DocuFlow.Core;
using System.Windows.Media;
using Microsoft.Win32;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;

    public SettingsWindow(SettingsViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        InitializeWorkflowPreviews();
        AttachShortcutMousePicker(WheelShortcutButton);
        InitializeNavigation();
        BuildActions();
        RefreshMacroList();
        RefreshWheelShortcut();
        _vm.PropertyChanged += OnShortcutSettingsChanged;
        ThemeManager.Current.Changed += OnThemeChanged;
        Closed += (_, _) =>
        {
            _vm.PropertyChanged -= OnShortcutSettingsChanged;
            ThemeManager.Current.Changed -= OnThemeChanged;
        };
        Deactivated += (_, _) =>
        {
            SettingHelpPopup.IsOpen = false;
            if (_shortcutPicker is not null) FinishPickingShortcut();
        };
        LocationChanged += (_, _) => SettingHelpPopup.IsOpen = false;
    }

    private void OnSwitchToStore(object sender, RoutedEventArgs e) => _vm.SwitchToStore();

    private void OnSettingHelpClick(object sender, RoutedEventArgs e)
    {
        var anchor = (Button)sender;
        if (SettingHelpPopup.IsOpen && SettingHelpPopup.PlacementTarget == anchor)
        {
            SettingHelpPopup.IsOpen = false;
            return;
        }

        SettingHelpPopup.PlacementTarget = anchor;
        SettingHelpPoints.ItemsSource = AutomationProperties.GetHelpText(anchor)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        SettingHelpPopup.IsOpen = true;
    }

    private void OnSettingsPageScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
            SettingHelpPopup.IsOpen = false;
    }

    /// <summary>The content root, for offscreen design-review renders.</summary>
    public FrameworkElement ContentRoot => (FrameworkElement)Content;

    private void OnThemeChanged()
    {
        _vm.Refresh();
        ApplyBackdrop();
        Editor.InvalidateVisual();
        if (ThemeManager.Current.AnimationsSuppressed || ThemeManager.Current.HighContrast) AnimatePageEntrance(false);
    }

    // ------------------------------------------------------------------ Wheel page

    private HashSet<string> _draft = [];
    private List<string> _draftOrder = [];
    private IReadOnlyList<WheelCategory> _catalog = [];
    private WheelCategory? _kind;
    private OperationMode _mode = OperationMode.Convert;

    /// <summary>Builds the pickers on first visit; edits go into a draft until Save.</summary>
    private void BuildWheelPage()
    {
        if (KindPicker.Children.Count > 0) return;
        _catalog = WheelPreviewCatalog.Build(_vm.WheelCatalog);
        _draft = new HashSet<string>(_vm.HiddenOptions, StringComparer.Ordinal);
        _draftOrder = _vm.OptionOrder.ToList();
        foreach (var category in _catalog)
        {
            var kind = category;
            var button = new RadioButton { Style = (Style)FindResource("Orbit.Segment"), GroupName = "WheelKind", Content = kind.Title };
            button.Checked += (_, _) => { _kind = kind; BuildModePicker(); };
            KindPicker.Children.Add(button);
        }
        Editor.Reordered += keys =>
        {
            // This wheel's order first, then everything else as it was.
            _draftOrder = [.. keys, .. _draftOrder.Where(k => !keys.Contains(k))];
            ShowEditor();
        };
        Editor.Toggled += key =>
        {
            if (!_draft.Remove(key)) _draft.Add(key);
            ShowEditor();
        };
        if (KindPicker.Children.Count > 0) ((RadioButton)KindPicker.Children[0]).IsChecked = true;
    }

    private void BuildModePicker()
    {
        ModePicker.Children.Clear();
        if (_kind is null) return;
        if (!_kind.Modes.Any(m => m.Mode == _mode)) _mode = _kind.Modes[0].Mode;
        foreach (var section in _kind.Modes)
        {
            var mode = section.Mode;
            var button = new RadioButton { Style = (Style)FindResource("Orbit.Segment"), GroupName = "WheelMode", Content = mode.ToString(), IsChecked = mode == _mode };
            button.Checked += (_, _) => { _mode = mode; ShowEditor(); };
            ModePicker.Children.Add(button);
        }
        ShowEditor();
    }

    private void ShowEditor()
    {
        var entries = _kind?.Modes.FirstOrDefault(m => m.Mode == _mode)?.Entries ?? [];
        var rank = _draftOrder.Select((k, i) => (k, i)).GroupBy(x => x.k).ToDictionary(g => g.Key, g => g.First().i);
        // A planned slice stays in its preview slot. Apply saved order only to configurable slices.
        var ordered = new Queue<WheelEntry>(entries.Where(entry => !entry.IsPlanned)
            .OrderBy(entry => rank.GetValueOrDefault(entry.Choice.Key, int.MaxValue)));
        Editor.Show(entries.Select(entry => entry.IsPlanned ? entry : ordered.Dequeue()).ToArray(), _draft);
        WheelPlannedHint.Visibility = entries.Any(entry => entry.IsPlanned) ? Visibility.Visible : Visibility.Collapsed;
        bool changed = !_draft.SetEquals(_vm.HiddenOptions) || !_draftOrder.SequenceEqual(_vm.OptionOrder);
        UnsavedText.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
        SaveWheelButton.IsEnabled = UndoWheelButton.IsEnabled = changed;
    }

    private void OnSaveWheel(object sender, RoutedEventArgs e)
    {
        _vm.SetWheel(_draft, _draftOrder);
        ShowEditor();
    }

    private void OnUndoWheel(object sender, RoutedEventArgs e)
    {
        _draft = new HashSet<string>(_vm.HiddenOptions, StringComparer.Ordinal);
        _draftOrder = _vm.OptionOrder.ToList();
        ShowEditor();
    }

    private void OnShowAll(object sender, RoutedEventArgs e)
    {
        _draft.Clear();
        _draftOrder.Clear(); // back to the default wheel: everything shown, default order
        ShowEditor();
    }

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose where DocuFlow saves new files" };
        if (_vm.HasOutputFolder && Directory.Exists(_vm.OutputFolderText))
            dialog.InitialDirectory = _vm.OutputFolderText;
        if (dialog.ShowDialog(this) == true) _vm.ChooseOutputFolder(dialog.FolderName);
    }

    private void OnGetHelp(object sender, RoutedEventArgs e) => _vm.OpenSupport("help", "about");

    private void OnQuitDocuFlow(object sender, RoutedEventArgs e) => _vm.Quit();

    private void OnSeeAboutUpgrade(object sender, RoutedEventArgs e) => _vm.ShowAboutUpgrade();

    private void OnCopyDetails(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetDataObject(_vm.SupportDetails(), copy: true); CopyDetailsButton.Content = "Copied"; }
        catch (System.Runtime.InteropServices.COMException) { CopyDetailsButton.Content = "Try again"; }
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this, "Restore all DocuFlow settings to their defaults?", "Reset settings",
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        if (answer == MessageBoxResult.OK)
        {
            _vm.ResetCommand.Execute(null);
            RefreshMacroList();
        }
    }
}
