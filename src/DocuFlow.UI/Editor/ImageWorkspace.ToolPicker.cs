using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private sealed record ToolVariant(string Name, string Glyph, string Description, string? Shortcut = null);

    private readonly DispatcherTimer _toolPickerCloseTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private Popup? _toolPicker;
    private bool _toolPickerUsesKeyboard;

    private void WireToolPicker(RadioButton anchor, string name, ToolVariant[] variants,
        Func<string> selectedMode, Action<ToolVariant> select, string? heading = null)
    {
        anchor.MouseEnter += (_, _) => Open(keyboard: false);
        anchor.MouseLeave += (_, _) => QueueToolPickerClose();
        anchor.Click += (_, _) => Open(keyboard: !anchor.IsMouseOver);
        anchor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Open(keyboard: true);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _toolPicker is not null)
            {
                DismissToolPicker();
                e.Handled = true;
            }
        };
        anchor.Unloaded += (_, _) => DismissToolPicker();
        AutomationProperties.SetHelpText(anchor, $"Opens the {name} picker.");

        void Open(bool keyboard) => OpenToolPicker(anchor, name, variants, selectedMode(), select, heading, keyboard);
    }

    private void InitializeToolPicker()
    {
        ToolScroll.ScrollChanged += (_, e) =>
        {
            if (e.VerticalChange != 0) DismissToolPicker();
        };
        _toolPickerCloseTimer.Tick += (_, _) =>
        {
            _toolPickerCloseTimer.Stop();
            if (_toolPicker?.PlacementTarget?.IsMouseOver != true && _toolPicker?.Child?.IsMouseOver != true)
                DismissToolPicker();
        };
    }

    private void ApplyToolVariant(string group, ToolVariant variant, string name, string? caption = null)
    {
        DismissToolPicker();
        var anchor = _tools[group];
        anchor.Content = caption ?? variant.Name;
        anchor.Tag = variant.Glyph;
        anchor.ToolTip = $"{variant.Name} · {name}";
        AutomationProperties.SetName(anchor, variant.Name);
        if (anchor.IsChecked != true) anchor.IsChecked = true;
        else if (_tool != variant.Name) UpdateTool(variant.Name);
    }

    private void QueueToolPickerClose()
    {
        if (_toolPicker is null || _toolPickerUsesKeyboard) return;
        _toolPickerCloseTimer.Stop();
        _toolPickerCloseTimer.Start();
    }

    internal void DismissToolPicker()
    {
        _toolPickerCloseTimer.Stop();
        var picker = _toolPicker;
        _toolPicker = null;
        _toolPickerUsesKeyboard = false;
        if (picker is not null) picker.IsOpen = false;
    }

    private void OpenToolPicker(RadioButton anchor, string name, ToolVariant[] variants,
        string selectedMode, Action<ToolVariant> select, string? heading, bool keyboard)
    {
        if (!keyboard && _toolPicker?.PlacementTarget == anchor)
        {
            _toolPickerCloseTimer.Stop();
            return;
        }
        DismissToolPicker();

        var choices = new StackPanel { MinWidth = 248 };
        KeyboardNavigation.SetDirectionalNavigation(choices, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(choices, KeyboardNavigationMode.Cycle);
        bool animate = !ThemeManager.Current.AnimationsSuppressed;
        var panel = new Border
        {
            Child = choices, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(5),
            Opacity = animate ? 0 : 1,
        };
        panel.SetResourceReference(BackgroundProperty, "Orbit.Surface");
        panel.SetResourceReference(BorderBrushProperty, "Orbit.Stroke");
        AutomationProperties.SetName(panel, name);
        panel.MouseEnter += (_, _) => _toolPickerCloseTimer.Stop();
        panel.MouseLeave += (_, _) => QueueToolPickerClose();
        panel.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (_toolPickerUsesKeyboard && !panel.IsKeyboardFocusWithin) DismissToolPicker();
        };
        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            DismissToolPicker();
            anchor.Focus();
        };

        var popup = new Popup
        {
            Child = panel, PlacementTarget = anchor, Placement = PlacementMode.Right,
            AllowsTransparency = true, StaysOpen = true,
        };
        if (heading is not null)
        {
            var title = Label(heading);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(11, 4, 8, 3);
            title.SetResourceReference(ForegroundProperty, "Orbit.TextSecondary");
            choices.Children.Add(title);
        }

        Button? selectedItem = null;
        foreach (var variant in variants)
        {
            var item = AddMode(variant);
            if (variant.Name == selectedMode) selectedItem = item;
        }
        _toolPicker = popup;
        _toolPickerUsesKeyboard = keyboard;
        popup.Opened += (_, _) =>
        {
            if (animate)
            {
                panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                    FillBehavior = FillBehavior.Stop,
                });
                panel.Opacity = 1;
            }
            if (keyboard) selectedItem?.Focus();
        };
        popup.IsOpen = true;

        Button AddMode(ToolVariant variant)
        {
            var (mode, glyph, description, shortcut) = variant;
            var row = new DockPanel();
            var marker = Label(selectedMode == mode ? "\uE73E" : "", "Orbit.Glyph");
            marker.Width = 18;
            marker.SetResourceReference(ForegroundProperty, "Orbit.AccentText");
            row.Children.Add(marker);
            var icon = Label(glyph, "Orbit.Glyph");
            icon.Margin = new Thickness(4, 0, 10, 0);
            row.Children.Add(icon);
            if (shortcut is not null)
            {
                var key = Label(shortcut);
                key.VerticalAlignment = VerticalAlignment.Center;
                key.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(key, Dock.Right);
                row.Children.Add(key);
            }
            var copy = new StackPanel();
            copy.Children.Add(Label(mode, "Orbit.Text.BodyStrong"));
            copy.Children.Add(Label(description));
            row.Children.Add(copy);
            var item = new Button
            {
                Content = row, Style = (Style)FindResource("Orbit.Button.Subtle"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 5, 6, 5),
            };
            if (selectedMode == mode) item.SetResourceReference(BackgroundProperty, "Orbit.AccentSubtle");
            AutomationProperties.SetName(item, mode);
            AutomationProperties.SetHelpText(item, description);
            item.Click += (_, _) =>
            {
                select(variant);
                anchor.Focus();
            };
            choices.Children.Add(item);
            return item;
        }
    }
}
