using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using DocuFlow.Infrastructure;

namespace DocuFlow.UI.Settings;

/// <summary>
/// Records a custom wheel shortcut. Esc cancels, and Backspace or Reset restores the default.
/// </summary>
public partial class SettingsWindow
{
    private bool _pickingShortcut;

    /// <summary>Handles the active shortcut when Windows delivers it to the app during recording.</summary>
    public bool ConfirmCurrentWheelShortcut()
    {
        if (!_pickingShortcut || !WheelShortcutButton.IsKeyboardFocusWithin) return false;
        FinishPickingShortcut();
        return true;
    }

    private void RefreshWheelShortcut()
    {
        WheelShortcutButton.Content = _pickingShortcut ? "Press keys or a mouse button…" : _vm.WheelShortcutText;
        WheelShortcutReset.Visibility = _vm.WheelShortcutIsDefault || _pickingShortcut ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowShortcutProblem(string? text)
    {
        WheelShortcutProblem.Text = text ?? "";
        WheelShortcutProblem.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnShortcutSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.WheelShortcutText))
        {
            ShowShortcutProblem(null);
            RefreshWheelShortcut();
        }
    }

    private bool _mouseHooked;

    private void OnWheelShortcutClick(object sender, RoutedEventArgs e)
    {
        if (!_mouseHooked)
        {
            // A mouse's side buttons (or Ctrl/Alt + middle click) can open the wheel too.
            _mouseHooked = true;
            WheelShortcutButton.PreviewMouseDown += (_, args) =>
            {
                if (!_pickingShortcut || DocuFlow.UI.Common.ShortcutInput.MouseKey(args.ChangedButton) is not (> 0 and var vk)) return;
                args.Handled = true;
                PickWheelShortcut(DocuFlow.UI.Common.ShortcutInput.HeldModifiers(), vk);
            };
            WheelShortcutButton.PreviewMouseUp += (_, args) => { if (DocuFlow.UI.Common.ShortcutInput.MouseKey(args.ChangedButton) > 0) args.Handled = true; };
        }
        _pickingShortcut = !_pickingShortcut;
        ShowShortcutProblem(null);
        RefreshWheelShortcut();
        if (_pickingShortcut) WheelShortcutButton.Focus();
    }

    private void OnWheelShortcutLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_pickingShortcut) return;
        _pickingShortcut = false;
        RefreshWheelShortcut();
    }

    private void OnWheelShortcutReset(object sender, RoutedEventArgs e) => UseWheelShortcut(KeyCombo.DefaultWheel);

    private void OnWheelShortcutRetry(object sender, RoutedEventArgs e)
    {
        ShowShortcutProblem(null);
        _vm.RetryWheelShortcut();
        if (_vm.KeyboardShortcutReady) WheelShortcutButton.Focus();
    }

    private void OnWheelShortcutKey(object sender, KeyEventArgs e)
    {
        if (!_pickingShortcut) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { _pickingShortcut = false; ShowShortcutProblem(null); RefreshWheelShortcut(); return; }
        if (key == Key.Back) { UseWheelShortcut(KeyCombo.DefaultWheel); return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return; // wait for the key itself
        PickWheelShortcut(DocuFlow.UI.Common.ShortcutInput.HeldModifiers(), (uint)KeyInterop.VirtualKeyFromKey(key));
    }

    private void PickWheelShortcut(uint modifiers, uint vk)
    {
        string? combo = KeyCombo.Normalize(KeyCombo.Format(modifiers, vk));
        if (combo is null)
        {
            ShowShortcutProblem(vk == KeyCombo.MouseMiddle ? "Hold Ctrl or Alt with the middle button: it's used everywhere on its own."
                : "Hold Ctrl or Alt and press a letter, number, F-key or Space, like Ctrl + Alt + Space. Or press a side button on your mouse.");
            return;
        }
        string? problem = KeyCombo.WheelShortcutConflict(modifiers, vk);
        if (problem is not null) { ShowShortcutProblem(problem); return; }
        CheckWheelShortcut(combo, ref problem);
        if (problem is not null) { ShowShortcutProblem(problem); return; }
        UseWheelShortcut(combo);
    }

    private void UseWheelShortcut(string combo)
    {
        if (!_vm.TrySetWheelShortcut(combo))
        {
            ShowShortcutProblem(_vm.KeyboardShortcutReady
                ? $"{KeyCombo.Display(combo)} is unavailable. {_vm.WheelShortcutText} is still active."
                : $"{KeyCombo.Display(combo)} is unavailable. Choose a different shortcut.");
            return;
        }
        FinishPickingShortcut();
    }

    private void FinishPickingShortcut()
    {
        _pickingShortcut = false;
        ShowShortcutProblem(null);
        RefreshWheelShortcut();
    }

    /// <summary>Design-review renders: the picker waiting for keys, or saying why a combination can't be used.</summary>
    public void PreviewShortcutPicker(bool picking, string? problem = null)
    {
        _pickingShortcut = picking;
        ShowShortcutProblem(problem);
        RefreshWheelShortcut();
    }

    /// <summary>Another reason <paramref name="combo"/> can't open the wheel (the Store version checks its own shortcuts).</summary>
    partial void CheckWheelShortcut(string combo, ref string? problem);
}
