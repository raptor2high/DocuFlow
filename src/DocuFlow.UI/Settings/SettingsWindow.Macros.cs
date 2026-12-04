using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocuFlow.Infrastructure;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private MacroEditorWindow? _macroEditor;

    public bool CaptureMacroKey(string combo) => _macroEditor?.CaptureHotkey(combo) == true;

    private void OnAddMacro(object sender, RoutedEventArgs e) => EditMacro(null);

    private void EditMacro(ShortcutMacro? macro)
    {
        if (!_vm.MacrosAvailable) return;
        var editor = new MacroEditorWindow(macro, _vm.MacroOptions, _vm.SaveMacro, _vm.DeleteMacro) { Owner = this };
        _macroEditor = editor;
        try { editor.ShowDialog(); }
        finally
        {
            _macroEditor = null;
            RefreshMacroList();
        }
    }

    private void RefreshMacroList()
    {
        MacroList.Children.Clear();
        if (!_vm.MacrosAvailable) return;
        foreach (var macro in _vm.ShortcutMacros)
        {
            var card = new Border { Style = (Style)FindResource("SettingsCard") };
            var row = new DockPanel();
            var edit = new Button
            {
                Content = "Edit",
                Style = (Style)FindResource("Orbit.Button.Standard"),
                MinWidth = 72,
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(edit, $"Edit {macro.Name}");
            edit.Click += (_, _) => EditMacro(macro);
            DockPanel.SetDock(edit, Dock.Right);
            row.Children.Add(edit);

            string sequence = macro.StepIds.Length == 1 ? "1 step" : $"{macro.StepIds.Length} steps";
            string? status = _vm.MacroStatus(macro);
            string detail = $"{KeyCombo.Display(macro.Shortcut)} · {sequence}";
            if (status is not null) detail += $" · {status}";
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = macro.Name, Style = (Style)FindResource("RowTitle"), TextWrapping = TextWrapping.Wrap });
            text.Children.Add(new TextBlock { Text = detail, Style = (Style)FindResource("RowHint"), TextWrapping = TextWrapping.Wrap });
            row.Children.Add(text);
            card.Child = row;
            MacroList.Children.Add(card);
        }
    }
}
