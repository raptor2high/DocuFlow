using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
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
        if (CaptureDockSetupShortcut(combo) || CaptureScenesSetupShortcut(combo)) return true;
        if (_shortcutPicker?.IsKeyboardFocusWithin != true) return false;
        if (KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key))
            PickWheelShortcut(modifiers, key);
        return true;
    }

    private void RefreshWheelShortcut()
    {
        WheelShortcutButton.Content = _keysWheelButton.Content = _vm.WheelShortcutText;
        _dockKeyButton.Content = _vm.DockShortcutText;
        DockPageKeyButton.Content = _vm.DockKeyLabel;
        _scenesKeyButton.Content = _vm.ScenesShortcutText;
        ScenesPageKeyButton.Content = _vm.ScenesKeyLabel;
        _mediaKeyButton.Content = _vm.MediaWheelShortcutText;
        _quickTogglesKeyButton.Content = _vm.QuickTogglesShortcutText;
        _clipboardWheelKeyButton.Content = _vm.ClipboardWheelShortcutText;
        _recentFilesKeyButton.Content = _vm.RecentFilesShortcutText;
        _justDeletedKeyButton.Content = _vm.JustDeletedShortcutText;
        _justClosedKeyButton.Content = _vm.JustClosedShortcutText;
        _textWheelKeyButton.Content = _vm.TextWheelShortcutText;
        _inputLockKeyButton.Content = _vm.InputLockShortcutText;
        if (_shortcutPicker is { } picker) picker.Content = "Press keys or a mouse button…";
        AutomationProperties.SetItemStatus(WheelShortcutButton, (string)WheelShortcutButton.Content);
        AutomationProperties.SetItemStatus(_keysWheelButton, (string)_keysWheelButton.Content);
        AutomationProperties.SetItemStatus(_dockKeyButton, (string)_dockKeyButton.Content);
        AutomationProperties.SetItemStatus(_scenesKeyButton, (string)_scenesKeyButton.Content);
        AutomationProperties.SetItemStatus(_mediaKeyButton, (string)_mediaKeyButton.Content);
        AutomationProperties.SetItemStatus(_quickTogglesKeyButton, (string)_quickTogglesKeyButton.Content);
        AutomationProperties.SetItemStatus(_clipboardWheelKeyButton, (string)_clipboardWheelKeyButton.Content);
        AutomationProperties.SetItemStatus(_recentFilesKeyButton, (string)_recentFilesKeyButton.Content);
        AutomationProperties.SetItemStatus(_justDeletedKeyButton, (string)_justDeletedKeyButton.Content);
        AutomationProperties.SetItemStatus(_justClosedKeyButton, (string)_justClosedKeyButton.Content);
        AutomationProperties.SetItemStatus(_textWheelKeyButton, (string)_textWheelKeyButton.Content);
        AutomationProperties.SetItemStatus(_inputLockKeyButton, (string)_inputLockKeyButton.Content);
        WheelShortcutReset.Visibility = _vm.WheelShortcutIsDefault || _shortcutPicker == WheelShortcutButton
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowShortcutProblem(string? text)
    {
        bool dock = _shortcutPicker == _dockKeyButton;
        bool dockPage = _shortcutPicker == DockPageKeyButton;
        bool scenes = _shortcutPicker == _scenesKeyButton;
        bool scenesPage = _shortcutPicker == ScenesPageKeyButton;
        bool media = _shortcutPicker == _mediaKeyButton;
        bool quickToggles = _shortcutPicker == _quickTogglesKeyButton;
        bool clipboardWheel = _shortcutPicker == _clipboardWheelKeyButton;
        bool recentFiles = _shortcutPicker == _recentFilesKeyButton;
        bool justDeleted = _shortcutPicker == _justDeletedKeyButton;
        bool justClosed = _shortcutPicker == _justClosedKeyButton;
        bool textWheel = _shortcutPicker == _textWheelKeyButton;
        bool inputLock = _shortcutPicker == _inputLockKeyButton;
        _dockKeyProblem.Text = dock ? text ?? "" : "";
        _dockKeyProblem.Visibility = dock && text is not null ? Visibility.Visible : Visibility.Collapsed;
        DockPageKeyProblem.Text = dockPage ? text ?? "" : "";
        DockPageKeyProblem.Visibility = dockPage && text is not null ? Visibility.Visible : Visibility.Collapsed;
        _scenesKeyProblem.Text = scenes ? text ?? "" : "";
        _scenesKeyProblem.Visibility = scenes && text is not null ? Visibility.Visible : Visibility.Collapsed;
        ScenesPageKeyProblem.Text = scenesPage ? text ?? "" : "";
        ScenesPageKeyProblem.Visibility = scenesPage && text is not null ? Visibility.Visible : Visibility.Collapsed;
        _mediaKeyProblem.Text = media ? text ?? "" : "";
        _mediaKeyProblem.Visibility = media && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (media && text is not null && _mediaKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_mediaKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _quickTogglesKeyProblem.Text = quickToggles ? text ?? "" : "";
        _quickTogglesKeyProblem.Visibility = quickToggles && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (quickToggles && text is not null && _quickTogglesKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_quickTogglesKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _clipboardWheelKeyProblem.Text = clipboardWheel ? text ?? "" : "";
        _clipboardWheelKeyProblem.Visibility = clipboardWheel && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (clipboardWheel && text is not null && _clipboardWheelKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_clipboardWheelKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _recentFilesKeyProblem.Text = recentFiles ? text ?? "" : "";
        _recentFilesKeyProblem.Visibility = recentFiles && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (recentFiles && text is not null && _recentFilesKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_recentFilesKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _justDeletedKeyProblem.Text = justDeleted ? text ?? "" : "";
        _justDeletedKeyProblem.Visibility = justDeleted && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (justDeleted && text is not null && _justDeletedKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_justDeletedKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _justClosedKeyProblem.Text = justClosed ? text ?? "" : "";
        _justClosedKeyProblem.Visibility = justClosed && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (justClosed && text is not null && _justClosedKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_justClosedKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _textWheelKeyProblem.Text = textWheel ? text ?? "" : "";
        _textWheelKeyProblem.Visibility = textWheel && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (textWheel && text is not null && _textWheelKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_textWheelKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _inputLockKeyProblem.Text = inputLock ? text ?? "" : "";
        _inputLockKeyProblem.Visibility = inputLock && text is not null ? Visibility.Visible : Visibility.Collapsed;
        if (inputLock && text is not null && _inputLockKeyProblem.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(_inputLockKeyProblem)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (dock || dockPage || scenes || scenesPage || media || quickToggles || clipboardWheel || recentFiles || justDeleted || justClosed || textWheel || inputLock) text = null;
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
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.SleepApps))
            RefreshSleepApps();
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(SettingsViewModel.WheelShortcutText) or nameof(SettingsViewModel.KeyboardShortcutReady) or
                nameof(SettingsViewModel.DockShortcutText) or nameof(SettingsViewModel.DockShortcutReady) or
                nameof(SettingsViewModel.ScenesShortcutText) or nameof(SettingsViewModel.ScenesShortcutReady) or
                nameof(SettingsViewModel.MediaWheelShortcutText) or nameof(SettingsViewModel.MediaWheelShortcutReady) or
                nameof(SettingsViewModel.QuickTogglesShortcutText) or nameof(SettingsViewModel.QuickTogglesShortcutReady) or
                nameof(SettingsViewModel.ClipboardWheelShortcutText) or nameof(SettingsViewModel.ClipboardWheelShortcutReady) or
                nameof(SettingsViewModel.RecentFilesShortcutText) or nameof(SettingsViewModel.RecentFilesShortcutReady) or
                nameof(SettingsViewModel.JustDeletedShortcutText) or nameof(SettingsViewModel.JustDeletedShortcutReady) or
                nameof(SettingsViewModel.JustClosedShortcutText) or nameof(SettingsViewModel.JustClosedShortcutReady) or
                nameof(SettingsViewModel.TextWheelShortcutText) or nameof(SettingsViewModel.TextWheelShortcutReady) or
                nameof(SettingsViewModel.InputLockShortcutText) or nameof(SettingsViewModel.InputLockShortcutReady))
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
        SetShortcutPicker(_shortcutPicker == button ? null : button);
    }

    private void OnLauncherKeyToggle(object sender, RoutedEventArgs e)
    {
        bool isDock = ReferenceEquals(sender, DockPageKeyToggle);
        string? problem = null;
        if (isDock)
        {
            bool enable = !_vm.DockShortcutEnabled;
            if (enable && _vm.DockPins.Count > 0)
                problem = _vm.SaveDockSetup(_vm.DockPins.ToArray(), _vm.SavedDockShortcut);
            else
                _vm.DockShortcutEnabled = enable;
        }
        else
        {
            bool enable = !_vm.ScenesShortcutEnabled;
            if (_vm.SavedScenes.Count > 0)
                problem = _vm.SaveScenesSetup(_vm.SavedScenes.ToArray(), changeKey: true, enable ? _vm.SavedScenesShortcut : null);
            else
                _vm.ScenesShortcutEnabled = enable;
        }

        var issue = isDock ? DockPageKeyProblem : ScenesPageKeyProblem;
        issue.Text = problem ?? "";
        issue.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        if (problem is not null && issue.IsVisible)
            UIElementAutomationPeer.CreatePeerForElement(issue)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void SetShortcutPicker(Button? button)
    {
        _shortcutPicker = button;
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
            if (_shortcutPicker == _dockKeyButton || _shortcutPicker == DockPageKeyButton) UseDockShortcut(KeyCombo.DefaultDock);
            else if (_shortcutPicker == _scenesKeyButton || _shortcutPicker == ScenesPageKeyButton) UseScenesShortcut(KeyCombo.DefaultScenes);
            else if (_shortcutPicker == _mediaKeyButton) UseMediaWheelShortcut(KeyCombo.DefaultMediaWheel);
            else if (_shortcutPicker == _quickTogglesKeyButton) UseQuickTogglesShortcut(KeyCombo.DefaultQuickToggles);
            else if (_shortcutPicker == _clipboardWheelKeyButton) UseClipboardWheelShortcut(KeyCombo.DefaultClipboardWheel);
            else if (_shortcutPicker == _recentFilesKeyButton) UseRecentFilesShortcut(KeyCombo.DefaultRecentFiles);
            else if (_shortcutPicker == _justDeletedKeyButton) UseJustDeletedShortcut(KeyCombo.DefaultJustDeleted);
            else if (_shortcutPicker == _justClosedKeyButton) UseJustClosedShortcut(KeyCombo.DefaultJustClosed);
            else if (_shortcutPicker == _textWheelKeyButton) UseTextWheelShortcut(KeyCombo.DefaultTextWheel);
            else if (_shortcutPicker == _inputLockKeyButton) UseInputLockShortcut(KeyCombo.DefaultInputLock);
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
        if (_shortcutPicker == _dockKeyButton || _shortcutPicker == DockPageKeyButton) { UseDockShortcut(combo); return; }
        if (_shortcutPicker == _scenesKeyButton || _shortcutPicker == ScenesPageKeyButton) { UseScenesShortcut(combo); return; }
        if (_shortcutPicker == _mediaKeyButton) { UseMediaWheelShortcut(combo); return; }
        if (_shortcutPicker == _quickTogglesKeyButton) { UseQuickTogglesShortcut(combo); return; }
        if (_shortcutPicker == _clipboardWheelKeyButton) { UseClipboardWheelShortcut(combo); return; }
        if (_shortcutPicker == _recentFilesKeyButton) { UseRecentFilesShortcut(combo); return; }
        if (_shortcutPicker == _justDeletedKeyButton) { UseJustDeletedShortcut(combo); return; }
        if (_shortcutPicker == _justClosedKeyButton) { UseJustClosedShortcut(combo); return; }
        if (_shortcutPicker == _textWheelKeyButton) { UseTextWheelShortcut(combo); return; }
        if (_shortcutPicker == _inputLockKeyButton) { UseInputLockShortcut(combo); return; }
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
        if (_shortcutPicker == DockPageKeyButton && !_vm.DockShortcutEnabled)
        {
            if (_vm.DockPins.Count > 0)
            {
                if (_vm.SaveDockSetup(_vm.DockPins.ToArray(), combo) is { } problem)
                {
                    ShowShortcutProblem(problem);
                    return;
                }
            }
            else
            {
                if (!_vm.TrySetDockShortcut(combo))
                {
                    ShowShortcutProblem("That shortcut is unavailable. Choose a different key.");
                    return;
                }
                _vm.DockShortcutEnabled = true;
            }
            FinishPickingShortcut();
            return;
        }
        UseLauncherShortcut(combo, _vm.TrySetDockShortcut, _vm.DockShortcutReady, _vm.DockShortcutText, "Dock");
    }

    private void UseScenesShortcut(string combo)
    {
        if (_shortcutPicker == ScenesPageKeyButton)
        {
            if (_vm.SaveScenesSetup(_vm.SavedScenes.ToArray(), changeKey: true, combo) is { } problem)
                ShowShortcutProblem(problem);
            else
                FinishPickingShortcut();
            return;
        }
        UseLauncherShortcut(combo, _vm.TrySetScenesShortcut, _vm.ScenesShortcutReady, _vm.ScenesShortcutText, "Scenes");
    }

    private void UseMediaWheelShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetMediaWheelShortcut, _vm.MediaWheelShortcutReady, _vm.MediaWheelShortcutText, "the Media wheel");

    private void UseQuickTogglesShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetQuickTogglesShortcut, _vm.QuickTogglesShortcutReady, _vm.QuickTogglesShortcutText, "Quick toggles");

    private void UseClipboardWheelShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetClipboardWheelShortcut, _vm.ClipboardWheelShortcutReady, _vm.ClipboardWheelShortcutText, "the Clipboard wheel");

    private void UseRecentFilesShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetRecentFilesShortcut, _vm.RecentFilesShortcutReady, _vm.RecentFilesShortcutText, "Recent files");

    private void UseJustDeletedShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetJustDeletedShortcut, _vm.JustDeletedShortcutReady, _vm.JustDeletedShortcutText, "Just deleted");

    private void UseJustClosedShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetJustClosedShortcut, _vm.JustClosedShortcutReady, _vm.JustClosedShortcutText, "Just closed");

    private void UseTextWheelShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetTextWheelShortcut, _vm.TextWheelShortcutReady, _vm.TextWheelShortcutText, "Text wheel");

    private void UseInputLockShortcut(string combo) =>
        UseLauncherShortcut(combo, _vm.TrySetInputLockShortcut, _vm.InputLockShortcutReady, _vm.InputLockShortcutText, "Input lock");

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
