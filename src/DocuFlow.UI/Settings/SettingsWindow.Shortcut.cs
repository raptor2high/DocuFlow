using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using DocuFlow.Infrastructure;

namespace DocuFlow.UI.Settings;

/// <summary>
/// Records a custom wheel shortcut. Esc cancels, and Backspace or Reset restores the default.
/// </summary>
public partial class SettingsWindow
{
    private Button? _shortcutPicker;

    /// <summary>Handles the active shortcut when Windows delivers it to the app during recording.</summary>
    public bool HandleRegisteredShortcut(string combo)
    {
        if (_shortcutPicker?.IsKeyboardFocusWithin != true) return false;
        if (KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key))
            PickWheelShortcut(modifiers, key);
        return true;
    }

    private void RefreshWheelShortcut()
    {
        WheelShortcutButton.Content = _keysWheelButton.Content = _vm.WheelShortcutText;
        _dockKeyButton.Content = _vm.DockShortcutText;
        _scenesKeyButton.Content = _vm.ScenesShortcutText;
        if (_shortcutPicker is { } picker) picker.Content = "Press keys or a mouse button…";
        AutomationProperties.SetItemStatus(WheelShortcutButton, (string)WheelShortcutButton.Content);
        AutomationProperties.SetItemStatus(_keysWheelButton, (string)_keysWheelButton.Content);
        AutomationProperties.SetItemStatus(_dockKeyButton, (string)_dockKeyButton.Content);
        AutomationProperties.SetItemStatus(_scenesKeyButton, (string)_scenesKeyButton.Content);
        WheelShortcutReset.Visibility = _vm.WheelShortcutIsDefault || _shortcutPicker == WheelShortcutButton
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowShortcutProblem(string? text)
    {
        bool dock = _shortcutPicker == _dockKeyButton;
        bool scenes = _shortcutPicker == _scenesKeyButton;
        _dockKeyProblem.Text = dock ? text ?? "" : "";
        _dockKeyProblem.Visibility = dock && text is not null ? Visibility.Visible : Visibility.Collapsed;
        _scenesKeyProblem.Text = scenes ? text ?? "" : "";
        _scenesKeyProblem.Visibility = scenes && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (dock || scenes) text = null;
        WheelShortcutProblem.Text = text ?? "";
        WheelShortcutProblem.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        _keysWheelProblem.Text = WheelShortcutProblem.Text;
        _keysWheelProblem.Visibility = WheelShortcutProblem.Visibility;
        if (text is not null && _keysWheelProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_keysWheelProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnShortcutSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.DockPins))
            RefreshDockPins();
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.SavedScenes))
            RefreshScenes();
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(SettingsViewModel.WheelShortcutText) or nameof(SettingsViewModel.KeyboardShortcutReady) or
                nameof(SettingsViewModel.DockShortcutText) or nameof(SettingsViewModel.DockShortcutReady) or
                nameof(SettingsViewModel.ScenesShortcutText) or nameof(SettingsViewModel.ScenesShortcutReady))
        {
            ShowShortcutProblem(null);
            ShowKeysResetStatus(null);
            RefreshWheelShortcut();
        }
    }

    private void AttachShortcutMousePicker(Button button)
    {
        MouseButton? capturedButton = null;
        button.PreviewMouseDown += (_, args) =>
        {
            if (_shortcutPicker != button || DocuFlow.UI.Common.ShortcutInput.MouseKey(args.ChangedButton) is not (> 0 and var vk)) return;
            args.Handled = true;
            capturedButton = args.ChangedButton;
            PickWheelShortcut(DocuFlow.UI.Common.ShortcutInput.HeldModifiers(), vk);
        };
        button.PreviewMouseUp += (_, args) =>
        {
            if (capturedButton != args.ChangedButton) return;
            capturedButton = null;
            args.Handled = true;
        };
    }

    private void OnWheelShortcutClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        _shortcutPicker = _shortcutPicker == button ? null : button;
        ShowShortcutProblem(null);
        ShowKeysResetStatus(null);
        RefreshWheelShortcut();
        _shortcutPicker?.Focus();
    }

    private void OnWheelShortcutLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _shortcutPicker)) FinishPickingShortcut();
    }

    private void OnWheelShortcutReset(object sender, RoutedEventArgs e) => UseWheelShortcut(KeyCombo.DefaultWheel);

    private void OnWheelShortcutRetry(object sender, RoutedEventArgs e)
    {
        ShowShortcutProblem(null);
        _vm.RetryWheelShortcut();
        if (_vm.KeyboardShortcutReady)
            (Keys.IsVisible ? _keysWheelButton : WheelShortcutButton).Focus();
    }

    private void OnWheelShortcutKey(object sender, KeyEventArgs e)
    {
        if (!ReferenceEquals(sender, _shortcutPicker)) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab) { FinishPickingShortcut(); return; }
        e.Handled = true;
        if (key == Key.Escape) { FinishPickingShortcut(); return; }
        if (key == Key.Back)
        {
            if (_shortcutPicker == _dockKeyButton) UseDockShortcut(KeyCombo.DefaultDock);
            else if (_shortcutPicker == _scenesKeyButton) UseScenesShortcut(KeyCombo.DefaultScenes);
            else UseWheelShortcut(KeyCombo.DefaultWheel);
            return;
        }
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
        if (_shortcutPicker == _dockKeyButton) { UseDockShortcut(combo); return; }
        if (_shortcutPicker == _scenesKeyButton) { UseScenesShortcut(combo); return; }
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

    private void UseDockShortcut(string combo)
    {
        UseLauncherShortcut(combo, _vm.TrySetDockShortcut, _vm.DockShortcutReady, _vm.DockShortcutText, "Dock");
    }

    private void UseScenesShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetScenesShortcut, _vm.ScenesShortcutReady, _vm.ScenesShortcutText, "Scenes");

    private void UseLauncherShortcut(string combo, Func<string, bool> trySet, bool ready, string current, string launcher)
    {
        if (trySet(combo)) { FinishPickingShortcut(); return; }
        ShowShortcutProblem(ready
            ? $"{KeyCombo.Display(combo)} is unavailable. {current} is still active for {launcher}."
            : $"{KeyCombo.Display(combo)} is unavailable. Choose a different shortcut.");
    }

    private void FinishPickingShortcut()
    {
        _shortcutPicker = null;
        ShowShortcutProblem(null);
        RefreshWheelShortcut();
    }

    /// <summary>Design-review renders: the picker waiting for keys, or saying why a combination can't be used.</summary>
    public void PreviewShortcutPicker(bool picking, string? problem = null)
    {
        _shortcutPicker = picking ? WheelShortcutButton : null;
        ShowShortcutProblem(problem);
        RefreshWheelShortcut();
    }

    /// <summary>Another reason <paramref name="combo"/> can't open the wheel (the Store version checks its own shortcuts).</summary>
    partial void CheckWheelShortcut(string combo, ref string? problem);
}
