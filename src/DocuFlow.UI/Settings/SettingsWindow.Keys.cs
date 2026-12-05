using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using DocuFlow.Infrastructure;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private TextBlock _keysResetStatus = null!;
    private Button _keysWheelButton = null!;
    private TextBlock _keysWheelProblem = null!;
    private Button _dockKeyButton = null!;
    private TextBlock _dockKeyProblem = null!;
    private Button _scenesKeyButton = null!;
    private TextBlock _scenesKeyProblem = null!;
    private Button _mediaKeyButton = null!;
    private TextBlock _mediaKeyProblem = null!;
    private Button _quickTogglesKeyButton = null!;
    private TextBlock _quickTogglesKeyProblem = null!;
    private Button _clipboardWheelKeyButton = null!;
    private TextBlock _clipboardWheelKeyProblem = null!;
    private Button _recentFilesKeyButton = null!;
    private TextBlock _recentFilesKeyProblem = null!;
    private Button _justDeletedKeyButton = null!;
    private TextBlock _justDeletedKeyProblem = null!;
    private Button _justClosedKeyButton = null!;
    private TextBlock _justClosedKeyProblem = null!;
    private Button _textWheelKeyButton = null!;
    private TextBlock _textWheelKeyProblem = null!;
    private Button _inputLockKeyButton = null!;
    private TextBlock _inputLockKeyProblem = null!;

    private void BuildKeysPage()
    {
        AddWorkflowHeader(Keys, "Keys", "Manage DocuFlow shortcuts and preview keys for upcoming tools.");
        var reset = WorkflowButton("Reset all keys");
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 0, 0, 16);
        reset.ToolTip = "Restore default key assignments and keep each shortcut’s On or Off setting.";
        reset.Click += OnResetAllKeys;
        Keys.Children.Add(reset);

        _keysResetStatus = KeyStatus("");
        _keysResetStatus.Margin = new Thickness(2, -8, 0, 12);
        _keysResetStatus.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(_keysResetStatus, AutomationLiveSetting.Polite);
        Keys.Children.Add(_keysResetStatus);

        _keysWheelButton = EditableKeyButton("Change the file wheel shortcut");
        var fileWheelToggle = KeyToggle("File wheel shortcut", planned: false);
        fileWheelToggle.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(SettingsViewModel.KeyboardShortcut)) { Mode = BindingMode.TwoWay });
        var wheel = AddKeyCard("\uE7F4", "The wheel", "Opens the wheel for the files you’ve selected.",
            KeyControls(_keysWheelButton, fileWheelToggle), primary: true);
        var status = KeyStatus("");
        var statusStyle = new Style(typeof(TextBlock), status.Style);
        var unavailable = new DataTrigger { Binding = new Binding(nameof(SettingsViewModel.CanRetryWheelShortcut)), Value = true };
        unavailable.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("Orbit.Danger")));
        statusStyle.Triggers.Add(unavailable);
        status.Style = statusStyle;
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.KeysWheelStatus)));
        wheel.Children.Add(status);
        var retry = WorkflowButton("Retry shortcut");
        retry.Style = (Style)FindResource("Orbit.Button.Link");
        retry.HorizontalAlignment = HorizontalAlignment.Left;
        retry.Click += OnWheelShortcutRetry;
        retry.SetBinding(VisibilityProperty, new Binding(nameof(SettingsViewModel.CanRetryWheelShortcut))
        {
            Converter = (IValueConverter)FindResource("BoolToVis"),
        });
        wheel.Children.Add(retry);
        _keysWheelProblem = KeyStatus("");
        _keysWheelProblem.Visibility = Visibility.Collapsed;
        _keysWheelProblem.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        AutomationProperties.SetLiveSetting(_keysWheelProblem, AutomationLiveSetting.Polite);
        wheel.Children.Add(_keysWheelProblem);

        AddKeysSection("YOUR WHEELS");
        AddDockKeyCard();
        (_scenesKeyButton, _scenesKeyProblem) = AddLauncherKeyCard("\uE7FC", "Scenes", "Choose a saved workspace to open its apps, websites, and folders.",
            nameof(SettingsViewModel.ScenesShortcutEnabled), nameof(SettingsViewModel.ScenesShortcutStatus),
            nameof(SettingsViewModel.CanRetryScenesShortcut), _vm.RetryScenesShortcut, () => _vm.ScenesShortcutReady);
        (_mediaKeyButton, _mediaKeyProblem) = AddLauncherKeyCard("\uE8D6", "Media wheel", "Play, pause, skip tracks, and adjust the volume.",
            nameof(SettingsViewModel.MediaWheelShortcutEnabled), nameof(SettingsViewModel.MediaWheelShortcutStatus),
            nameof(SettingsViewModel.CanRetryMediaWheelShortcut), _vm.RetryMediaWheelShortcut, () => _vm.MediaWheelShortcutReady, "Wheels");
        (_quickTogglesKeyButton, _quickTogglesKeyProblem) = AddLauncherKeyCard("\uE9E9", "Quick toggles", "Control Wi-Fi, Bluetooth, the default microphone, and DocuFlow’s theme.",
            nameof(SettingsViewModel.QuickTogglesShortcutEnabled), nameof(SettingsViewModel.QuickTogglesShortcutStatus),
            nameof(SettingsViewModel.CanRetryQuickTogglesShortcut), _vm.RetryQuickTogglesShortcut, () => _vm.QuickTogglesShortcutReady, "Wheels");
        (_clipboardWheelKeyButton, _clipboardWheelKeyProblem) = AddLauncherKeyCard("\uE77F", "Clipboard wheel", "Reuse recent copies. Choose a different shortcut to keep Ctrl + Alt + V for Word’s Paste Special.",
            nameof(SettingsViewModel.ClipboardWheelShortcutEnabled), nameof(SettingsViewModel.ClipboardWheelShortcutStatus),
            nameof(SettingsViewModel.CanRetryClipboardWheelShortcut), _vm.RetryClipboardWheelShortcut, () => _vm.ClipboardWheelShortcutReady, "Wheels");
        (_recentFilesKeyButton, _recentFilesKeyProblem) = AddLauncherKeyCard("\uE823", "Recent files", "Open or drag out copies of your recent files.",
            nameof(SettingsViewModel.RecentFilesShortcutEnabled), nameof(SettingsViewModel.RecentFilesShortcutStatus),
            nameof(SettingsViewModel.CanRetryRecentFilesShortcut), _vm.RetryRecentFilesShortcut, () => _vm.RecentFilesShortcutReady, "Wheels");
        (_justDeletedKeyButton, _justDeletedKeyProblem) = AddLauncherKeyCard("\uE74D", "Just deleted", "Restore recently deleted items from the Recycle Bin.",
            nameof(SettingsViewModel.JustDeletedShortcutEnabled), nameof(SettingsViewModel.JustDeletedShortcutStatus),
            nameof(SettingsViewModel.CanRetryJustDeletedShortcut), _vm.RetryJustDeletedShortcut, () => _vm.JustDeletedShortcutReady, "Wheels");
        (_justClosedKeyButton, _justClosedKeyProblem) = AddLauncherKeyCard("\uE7A7", "Just closed", "Reopen recently closed folders, saved documents, and apps.",
            nameof(SettingsViewModel.JustClosedShortcutEnabled), nameof(SettingsViewModel.JustClosedShortcutStatus),
            nameof(SettingsViewModel.CanRetryJustClosedShortcut), _vm.RetryJustClosedShortcut, () => _vm.JustClosedShortcutReady, "Wheels");
        (_textWheelKeyButton, _textWheelKeyProblem) = AddLauncherKeyCard("\uE8D2", "Text wheel", "Work with selected text. Copy it as plain text, change its case, search, make a QR code, save a note, or set a reminder.",
            nameof(SettingsViewModel.TextWheelShortcutEnabled), nameof(SettingsViewModel.TextWheelShortcutStatus),
            nameof(SettingsViewModel.CanRetryTextWheelShortcut), _vm.RetryTextWheelShortcut, () => _vm.TextWheelShortcutReady, "Wheels");

        AddKeysSection("IN FILE EXPLORER");
        AddPeekSettings(Keys, keyCard: true);
        var tip = WorkflowText("To use a mouse side button, select the shortcut you want to change, then press the button.", "RowHint");
        tip.Margin = new Thickness(2, 12, 0, 0);
        Keys.Children.Add(tip);

        AddKeysSection("MOUSE AND KEYBOARD");
        AddInputLockSettings();
        var focusToggle = KeyToggle("Focus follows the mouse");
        var focus = AddKeyCard("\uE962", "Focus follows the mouse",
            "Activate the window under the pointer without clicking. This Windows setting applies while DocuFlow is running.", focusToggle);
        focus.Children.Add(KeyStatus("Planned."));

        AddKeysSection("SLEEP IN THESE APPS");
        Keys.Children.Add(WorkflowText("Planned. In apps you choose, including games, DocuFlow’s shortcuts, drag trigger, Peek, snippets, and screen corners pause so the app gets your input.", "RowHint"));
        var addApp = WorkflowButton("Add an app", planned: true);
        addApp.HorizontalAlignment = HorizontalAlignment.Left;
        addApp.Margin = new Thickness(0, 10, 0, 0);
        Keys.Children.Add(addApp);
    }

    private void AddInputLockSettings()
    {
        (_inputLockKeyButton, _inputLockKeyProblem) = AddLauncherKeyCard("\uE72E", "Input lock",
            "Lock the keyboard and mouse while cleaning or watching a video. Use the same shortcut to unlock.",
            nameof(SettingsViewModel.InputLockShortcutEnabled), nameof(SettingsViewModel.InputLockShortcutStatus),
            nameof(SettingsViewModel.CanRetryInputLockShortcut), _vm.RetryInputLockShortcut, () => _vm.InputLockShortcutReady,
            showManage: false);

        var mouseToggle = KeyToggle("Lock the mouse too", planned: false);
        mouseToggle.SetBinding(CheckBox.IsCheckedProperty,
            new Binding(nameof(SettingsViewModel.InputLockMouse)) { Mode = BindingMode.TwoWay });
        mouseToggle.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanChangeInputLockMouse)));
        var labels = new StackPanel();
        labels.Children.Add(WorkflowText("Lock the mouse too", "Orbit.Text.BodyStrong"));
        labels.Children.Add(WorkflowText("Turn this off to keep using the mouse, for example to pause a video.", "RowHint"));
        var row = new DockPanel();
        DockPanel.SetDock(mouseToggle, Dock.Right);
        mouseToggle.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(mouseToggle);
        row.Children.Add(labels);

        var content = new StackPanel();
        content.Children.Add(row);
        var trial = WorkflowButton("Try it now");
        trial.HorizontalAlignment = HorizontalAlignment.Left;
        trial.Margin = new Thickness(0, 9, 0, 4);
        trial.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanTryInputLock)));
        trial.Click += (_, _) => _vm.TryInputLock();
        content.Children.Add(trial);
        content.Children.Add(WorkflowText("The test unlocks after 15 seconds. To recover, hold Esc for 3 seconds and release it, or press Ctrl + Alt + Delete and choose Cancel.", "RowHint"));
        var card = WorkflowCard(content);
        card.Margin = new Thickness(36, 0, 0, 6);
        card.SetBinding(VisibilityProperty, new Binding(nameof(SettingsViewModel.InputLockShortcutEnabled))
        {
            Converter = (IValueConverter)FindResource("BoolToVis"),
        });
        Keys.Children.Add(card);
    }

    private void OnResetAllKeys(object sender, RoutedEventArgs e)
    {
        var pending = new List<(string Name, string Default, Func<bool> TryReset, Func<bool> Ready, Func<string> Saved)>();
        if (!_vm.WheelShortcutIsDefault || _vm.CanRetryWheelShortcut)
            pending.Add(("the wheel", KeyCombo.DefaultWheel, () => _vm.TrySetWheelShortcut(KeyCombo.DefaultWheel), () => _vm.KeyboardShortcutReady, () => _vm.WheelShortcutText));
        if (!_vm.DockShortcutIsDefault || _vm.CanRetryDockShortcut)
            pending.Add(("Dock", KeyCombo.DefaultDock, () => _vm.TrySetDockShortcut(KeyCombo.DefaultDock), () => _vm.DockShortcutReady, () => _vm.DockShortcutText));
        if (!_vm.ScenesShortcutIsDefault || _vm.CanRetryScenesShortcut)
            pending.Add(("Scenes", KeyCombo.DefaultScenes, () => _vm.TrySetScenesShortcut(KeyCombo.DefaultScenes), () => _vm.ScenesShortcutReady, () => _vm.ScenesShortcutText));
        if (!_vm.MediaWheelShortcutIsDefault || _vm.CanRetryMediaWheelShortcut)
            pending.Add(("the Media wheel", KeyCombo.DefaultMediaWheel, () => _vm.TrySetMediaWheelShortcut(KeyCombo.DefaultMediaWheel), () => _vm.MediaWheelShortcutReady, () => _vm.MediaWheelShortcutText));
        if (!_vm.QuickTogglesShortcutIsDefault || _vm.CanRetryQuickTogglesShortcut)
            pending.Add(("Quick toggles", KeyCombo.DefaultQuickToggles, () => _vm.TrySetQuickTogglesShortcut(KeyCombo.DefaultQuickToggles), () => _vm.QuickTogglesShortcutReady, () => _vm.QuickTogglesShortcutText));
        if (!_vm.ClipboardWheelShortcutIsDefault || _vm.CanRetryClipboardWheelShortcut)
            pending.Add(("the Clipboard wheel", KeyCombo.DefaultClipboardWheel, () => _vm.TrySetClipboardWheelShortcut(KeyCombo.DefaultClipboardWheel), () => _vm.ClipboardWheelShortcutReady, () => _vm.ClipboardWheelShortcutText));
        if (!_vm.RecentFilesShortcutIsDefault || _vm.CanRetryRecentFilesShortcut)
            pending.Add(("Recent files", KeyCombo.DefaultRecentFiles, () => _vm.TrySetRecentFilesShortcut(KeyCombo.DefaultRecentFiles), () => _vm.RecentFilesShortcutReady, () => _vm.RecentFilesShortcutText));
        if (!_vm.JustDeletedShortcutIsDefault || _vm.CanRetryJustDeletedShortcut)
            pending.Add(("Just deleted", KeyCombo.DefaultJustDeleted, () => _vm.TrySetJustDeletedShortcut(KeyCombo.DefaultJustDeleted), () => _vm.JustDeletedShortcutReady, () => _vm.JustDeletedShortcutText));
        if (!_vm.JustClosedShortcutIsDefault || _vm.CanRetryJustClosedShortcut)
            pending.Add(("Just closed", KeyCombo.DefaultJustClosed, () => _vm.TrySetJustClosedShortcut(KeyCombo.DefaultJustClosed), () => _vm.JustClosedShortcutReady, () => _vm.JustClosedShortcutText));
        if (!_vm.TextWheelShortcutIsDefault || _vm.CanRetryTextWheelShortcut)
            pending.Add(("Text wheel", KeyCombo.DefaultTextWheel, () => _vm.TrySetTextWheelShortcut(KeyCombo.DefaultTextWheel), () => _vm.TextWheelShortcutReady, () => _vm.TextWheelShortcutText));
        if (!_vm.InputLockShortcutIsDefault || _vm.CanRetryInputLockShortcut)
            pending.Add(("Input lock", KeyCombo.DefaultInputLock, () => _vm.TrySetInputLockShortcut(KeyCombo.DefaultInputLock), () => _vm.InputLockShortcutReady, () => _vm.InputLockShortcutText));
        if (pending.Count == 0)
        {
            ShowKeysResetStatus($"The wheel already uses {KeyCombo.Display(KeyCombo.DefaultWheel)}. The other shortcuts also use their defaults.");
            return;
        }

        // A successful reset can release a key that another shortcut needs for its default.
        int previousCount;
        do
        {
            previousCount = pending.Count;
            pending.RemoveAll(item => item.TryReset());
        } while (pending.Count > 0 && pending.Count < previousCount);

        if (pending.Count == 0)
        {
            ShowKeysResetStatus($"Default restored. The wheel uses {KeyCombo.Display(KeyCombo.DefaultWheel)}. The other shortcuts use their defaults.");
            return;
        }

        string problems = string.Join(" ", pending.Select(item => $"{KeyCombo.Display(item.Default)} is unavailable for {item.Name}. " +
            (item.Ready() ? $"{item.Saved()} is still active." : "Your saved shortcut is unchanged.")));
        ShowKeysResetStatus(problems + " Try again when the keys are free.", failed: true);
    }

    private void AddDockKeyCard()
    {
        (_dockKeyButton, _dockKeyProblem) = AddLauncherKeyCard("\uECA5", "Dock", "Open your pinned apps, websites, and folders.",
            nameof(SettingsViewModel.DockShortcutEnabled), nameof(SettingsViewModel.DockShortcutStatus),
            nameof(SettingsViewModel.CanRetryDockShortcut), _vm.RetryDockShortcut, () => _vm.DockShortcutReady);
    }

    private (Button Button, TextBlock Problem) AddLauncherKeyCard(string glyph, string name, string description, string enabledProperty,
        string statusProperty, string retryProperty, Action retryShortcut, Func<bool> shortcutReady, string? managePage = null, bool showManage = true)
    {
        var key = EditableKeyButton($"Change the {name} shortcut");
        var toggle = KeyToggle($"{name} shortcut", planned: false);
        toggle.SetBinding(CheckBox.IsCheckedProperty, new Binding(enabledProperty) { Mode = BindingMode.TwoWay });
        var labels = AddKeyCard(glyph, name, description, KeyControls(key, toggle));
        var status = KeyStatus("");
        status.SetBinding(TextBlock.TextProperty, new Binding(statusProperty));
        labels.Children.Add(status);
        var problem = KeyStatus("");
        problem.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        problem.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Polite);
        labels.Children.Add(problem);
        var actions = new WrapPanel();
        var actionStyle = (Style)FindResource("Orbit.Button.Link");
        if (showManage)
        {
            var manage = WorkflowButton($"Manage {name}");
            manage.Style = actionStyle;
            manage.Click += (_, _) => ShowPage(managePage ?? name);
            actions.Children.Add(manage);
        }
        var retry = WorkflowButton($"Retry {name} shortcut");
        retry.Style = actionStyle;
        if (showManage) retry.Margin = new Thickness(8, 0, 0, 0);
        retry.Click += (_, _) => { ShowShortcutProblem(null); retryShortcut(); if (shortcutReady()) key.Focus(); };
        retry.SetBinding(VisibilityProperty, new Binding(retryProperty)
        {
            Converter = (IValueConverter)FindResource("BoolToVis"),
        });
        actions.Children.Add(retry);
        labels.Children.Add(actions);
        return (key, problem);
    }

    private Button EditableKeyButton(string name)
    {
        var button = KeyButton("", planned: false);
        button.ContentTemplate = (DataTemplate)FindResource("WheelShortcutLabel");
        button.ToolTip = "Select to record keys or a mouse button. Esc cancels.";
        AutomationProperties.SetName(button, name);
        button.Click += OnWheelShortcutClick;
        button.PreviewKeyDown += OnWheelShortcutKey;
        button.LostKeyboardFocus += OnWheelShortcutLostFocus;
        AttachShortcutMousePicker(button);
        return button;
    }

    private void ShowKeysResetStatus(string? message, bool failed = false)
    {
        _keysResetStatus.Text = message ?? "";
        _keysResetStatus.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        _keysResetStatus.SetResourceReference(TextBlock.ForegroundProperty, failed ? "Orbit.Danger" : "Orbit.TextSecondary");
        if (message is not null)
            UIElementAutomationPeer.CreatePeerForElement(_keysResetStatus)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private Button KeyButton(string text, bool planned = true)
    {
        var button = WorkflowButton(text, planned);
        button.Width = 152;
        button.MinHeight = 34;
        button.Padding = new Thickness(8, 3, 8, 3);
        return button;
    }

    private CheckBox KeyToggle(string name, bool planned = true)
    {
        var toggle = new CheckBox { Style = (Style)FindResource("Orbit.ToggleSwitch"), IsEnabled = !planned };
        AutomationProperties.SetName(toggle, name);
        if (planned)
        {
            toggle.ToolTip = "Planned feature";
            ToolTipService.SetShowOnDisabled(toggle, true);
        }
        return toggle;
    }

    private static StackPanel KeyControls(Button button, CheckBox toggle)
    {
        toggle.Margin = new Thickness(10, 0, 0, 0);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(button);
        controls.Children.Add(toggle);
        return controls;
    }

    private void AddKeysSection(string title)
    {
        var heading = WorkflowText(title, "RowHint");
        heading.Margin = new Thickness(2, 22, 0, 9);
        heading.FontWeight = FontWeights.Bold;
        heading.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Accent");
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        Keys.Children.Add(heading);
    }

    private TextBlock KeyStatus(string text)
    {
        var status = WorkflowText(text, "RowHint");
        status.FontWeight = FontWeights.SemiBold;
        return status;
    }

    private StackPanel AddKeyCard(string glyph, string title, string description, FrameworkElement controls, bool primary = false)
    {
        var icon = WorkflowText(glyph, "Orbit.Glyph");
        icon.FontSize = 17;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var badge = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
            Margin = new Thickness(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center, Child = icon,
        };
        badge.SetResourceReference(Border.BackgroundProperty, primary ? "Orbit.AccentSubtle" : "Orbit.SurfaceAlt");
        icon.SetResourceReference(TextBlock.ForegroundProperty, primary ? "Orbit.Accent" : "Orbit.TextSecondary");

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(WorkflowText(title, "Orbit.Text.BodyStrong"));
        labels.Children.Add(WorkflowText(description, "RowHint"));
        var row = new DockPanel();
        row.Children.Add(badge);
        DockPanel.SetDock(controls, Dock.Right);
        controls.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(controls);
        row.Children.Add(labels);
        var card = WorkflowCard(row);
        card.Padding = new Thickness(17, 12, 17, 12);
        card.MinHeight = 78;
        if (primary)
        {
            card.BorderThickness = new Thickness(3, 1, 1, 1);
            card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Accent");
        }
        Keys.Children.Add(card);
        return labels;
    }
}
