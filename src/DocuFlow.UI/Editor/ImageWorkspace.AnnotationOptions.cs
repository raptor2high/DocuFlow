using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private const string TextGlyph = "\uE8D2";
    private const string LabelGlyph = "\uE8EC";
    private static readonly (string Name, uint Rgb)[] AnnotationPalette =
    [
        ("Red", 0xEF4545), ("Orange", 0xFF8A3D), ("Yellow", 0xFFD754), ("Green", 0x209A60),
        ("Blue", 0x146FE3), ("Magenta", 0xDA489D), ("White", 0xFFFFFF), ("Black", 0x000000),
    ];
    private static readonly (string Name, string Family)[] AnnotationFaces =
        [("Sans", "Segoe UI"), ("Serif", "Georgia"), ("Mono", "Consolas"), ("Hand", "Segoe Print"), ("Bold", "Impact")];

    private string _annotationMode = "Text";
    private uint _annotationRgb = 0xFF8A3D;
    private int _annotationSize = 1;
    private int _annotationFace;
    private TextBackground _annotationBackground = TextBackground.Contrast;
    private bool _annotationBold = true;
    private bool _annotationOutline;
    private bool _annotationShadow;
    private readonly DispatcherTimer _annotationCloseTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private Popup? _annotationPicker;
    private bool _annotationPickerUsesKeyboard;

    internal void SelectAnnotationMode(string mode)
    {
        DismissAnnotationPicker();
        _annotationMode = mode;
        var anchor = _tools["Text"];
        anchor.Content = mode;
        anchor.Tag = mode == "Text" ? TextGlyph : LabelGlyph;
        anchor.ToolTip = $"{mode} · Choose Text or Label";
        AutomationProperties.SetName(anchor, mode);
        AutomationProperties.SetHelpText(anchor, "Opens the Text and Label picker.");
        if (anchor.IsChecked != true) anchor.IsChecked = true;
        else if (_tool != mode) UpdateTool(mode);
    }

    private void WireAnnotationPicker(RadioButton anchor)
    {
        anchor.MouseEnter += (_, _) =>
        {
            _annotationCloseTimer.Stop();
            OpenAnnotationPicker(anchor, keyboard: false);
        };
        anchor.MouseLeave += (_, _) => QueueAnnotationPickerClose();
        anchor.Click += (_, _) => OpenAnnotationPicker(anchor, keyboard: !anchor.IsMouseOver);
        anchor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                OpenAnnotationPicker(anchor, keyboard: true);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _annotationPicker is not null)
            {
                DismissAnnotationPicker();
                e.Handled = true;
            }
        };
        anchor.Unloaded += (_, _) => DismissAnnotationPicker();
        ToolScroll.ScrollChanged += (_, e) =>
        {
            if (e.VerticalChange != 0) DismissAnnotationPicker();
        };
        _annotationCloseTimer.Tick += (_, _) =>
        {
            _annotationCloseTimer.Stop();
            if (!anchor.IsMouseOver && _annotationPicker?.Child?.IsMouseOver != true)
                DismissAnnotationPicker();
        };
    }

    private void QueueAnnotationPickerClose()
    {
        if (_annotationPicker is null || _annotationPickerUsesKeyboard) return;
        _annotationCloseTimer.Stop();
        _annotationCloseTimer.Start();
    }

    internal void DismissAnnotationPicker()
    {
        _annotationCloseTimer.Stop();
        var picker = _annotationPicker;
        _annotationPicker = null;
        _annotationPickerUsesKeyboard = false;
        if (picker is not null) picker.IsOpen = false;
    }

    private void OpenAnnotationPicker(RadioButton anchor, bool keyboard)
    {
        if (_annotationPicker is not null)
        {
            if (keyboard) DismissAnnotationPicker();
            else return;
        }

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
        AutomationProperties.SetName(panel, "Text and Label");
        panel.MouseEnter += (_, _) => _annotationCloseTimer.Stop();
        panel.MouseLeave += (_, _) => QueueAnnotationPickerClose();
        panel.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (_annotationPickerUsesKeyboard && !panel.IsKeyboardFocusWithin) DismissAnnotationPicker();
        };
        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            DismissAnnotationPicker();
            anchor.Focus();
        };

        var popup = new Popup
        {
            Child = panel, PlacementTarget = anchor, Placement = PlacementMode.Right,
            AllowsTransparency = true, StaysOpen = true,
        };
        var text = AddMode("Text", "Text in a box", TextGlyph, "T");
        var label = AddMode("Label", "Text on a coloured background", LabelGlyph);
        _annotationPicker = popup;
        _annotationPickerUsesKeyboard = keyboard;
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
            if (keyboard) (_annotationMode == "Text" ? text : label).Focus();
        };
        popup.IsOpen = true;

        Button AddMode(string name, string description, string glyph, string shortcut = "")
        {
            var row = new DockPanel();
            var marker = Label(_annotationMode == name ? "\uE73E" : "", "Orbit.Glyph");
            marker.Width = 18;
            marker.SetResourceReference(ForegroundProperty, "Orbit.AccentText");
            row.Children.Add(marker);
            var icon = Label(glyph, "Orbit.Glyph");
            icon.Margin = new Thickness(4, 0, 10, 0);
            row.Children.Add(icon);
            if (shortcut.Length > 0)
            {
                var key = Label(shortcut);
                key.VerticalAlignment = VerticalAlignment.Center;
                key.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(key, Dock.Right);
                row.Children.Add(key);
            }
            var copy = new StackPanel();
            copy.Children.Add(Label(name, "Orbit.Text.BodyStrong"));
            copy.Children.Add(Label(description));
            row.Children.Add(copy);
            var item = new Button
            {
                Content = row, Style = (Style)FindResource("Orbit.Button.Subtle"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 5, 6, 5),
            };
            if (_annotationMode == name) item.SetResourceReference(BackgroundProperty, "Orbit.AccentSubtle");
            AutomationProperties.SetName(item, name);
            AutomationProperties.SetHelpText(item, description);
            item.Click += (_, _) =>
            {
                SelectAnnotationMode(name);
                anchor.Focus();
            };
            choices.Children.Add(item);
            return item;
        }
    }

    private void RenderAnnotationOptions(TextBlock title)
    {
        bool isText = _tool == "Text";
        title.Margin = new Thickness(0, 0, 10, 0);
        ToolOptions.Children.Add(title);

        var colour = new SolidColorBrush(AnnotationColor(_annotationRgb));
        AddAnnotationPalette(colour);
        AddAnnotationSegments("Text size", ["S", "M", "L", "XL"], _annotationSize, index =>
        {
            _annotationSize = index;
            UpdateAnnotationStyle(sizeChanged: true);
        });
        if (!isText)
        {
            AddAnnotationHint("Click, type, then press Enter");
            return;
        }

        AddAnnotationSegments("Typeface", AnnotationFaces.Select(face => (object)new TextBlock
        {
            Text = face.Name, FontFamily = new FontFamily(face.Family),
            LineHeight = 17, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        }).ToArray(), _annotationFace, index =>
        {
            _annotationFace = index;
            UpdateAnnotationStyle(sizeChanged: false);
        });

        var effects = new StackPanel { Orientation = Orientation.Horizontal };
        AddEffect("B", "Bold weight", _annotationBold, value => _annotationBold = value);
        AddEffect("Outline", "Text outline", _annotationOutline, value => _annotationOutline = value);
        AddEffect("Shadow", "Text shadow", _annotationShadow, value => _annotationShadow = value);
        AddAnnotationGroup(effects);

        AddAnnotationSegments("Text background",
            [BackgroundSample(TextBackground.Plain), BackgroundSample(TextBackground.Filled), BackgroundSample(TextBackground.Contrast)],
            (int)_annotationBackground,
            index =>
            {
                _annotationBackground = (TextBackground)index;
                UpdateAnnotationStyle(sizeChanged: false);
            }, ["Plain", "Filled", "Contrast backing"]);
        AddAnnotationHint("Drag a box and type");

        void AddEffect(string caption, string name, bool isChecked, Action<bool> change)
        {
            var toggle = new ToggleButton { Content = caption, IsChecked = isChecked };
            toggle.Style = (Style)FindResource("AnnotationEffect");
            AutomationProperties.SetName(toggle, name);
            toggle.ToolTip = name;
            toggle.Checked += (_, _) => Apply(true);
            toggle.Unchecked += (_, _) => Apply(false);
            effects.Children.Add(toggle);

            void Apply(bool value)
            {
                change(value);
                UpdateAnnotationStyle(sizeChanged: false);
            }
        }

        Border BackgroundSample(TextBackground kind)
        {
            var sample = new Border { CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0, 4, 0) };
            var letters = new TextBlock { Text = "Aa", Foreground = colour, FontWeight = FontWeights.SemiBold };
            if (kind == TextBackground.Filled)
            {
                sample.Background = colour;
                letters.Foreground = TextOn(colour.Color);
                colour.Changed += (_, _) => letters.Foreground = TextOn(colour.Color);
            }
            else if (kind == TextBackground.Contrast)
            {
                sample.Background = TextPlate(colour.Color);
                colour.Changed += (_, _) => sample.Background = TextPlate(colour.Color);
            }
            sample.Child = letters;
            return sample;
        }
    }

    private void AddAnnotationPalette(SolidColorBrush colour)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 9, 0),
        };
        var swatches = new List<(RadioButton Button, uint Rgb)>();
        var hex = new TextBox
        {
            Text = $"#{_annotationRgb:X6}", Width = 86, Height = 32, MaxLength = 7,
            FontSize = 12.5, Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(8, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Enter a six-digit hex colour",
        };
        hex.SetResourceReference(BackgroundProperty, "Orbit.SurfaceBase");
        hex.SetResourceReference(BorderBrushProperty, "Orbit.Stroke");
        AutomationProperties.SetName(hex, "Custom hex colour");
        bool updating = false;
        uint displayedRgb = _annotationRgb;
        foreach (var (name, rgb) in AnnotationPalette)
        {
            var swatch = new RadioButton
            {
                Background = new SolidColorBrush(AnnotationColor(rgb)), IsChecked = rgb == _annotationRgb,
                Style = (Style)FindResource("AnnotationSwatch"), ToolTip = $"{name} · #{rgb:X6}",
            };
            AutomationProperties.SetName(swatch, name);
            swatch.Checked += (_, _) =>
            {
                if (!updating) SetColour(rgb);
            };
            row.Children.Add(swatch);
            swatches.Add((swatch, rgb));
        }
        row.Children.Add(hex);
        hex.LostKeyboardFocus += (_, _) => ReadHex();
        hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { ReadHex(); e.Handled = true; }
            else if (e.Key == Key.Escape) { hex.Text = $"#{_annotationRgb:X6}"; e.Handled = true; }
        };
        ToolOptions.Children.Add(row);

        void ReadHex()
        {
            var text = hex.Text.Trim().TrimStart('#');
            if (text.Length == 6 && uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            {
                if (displayedRgb != rgb) SetColour(rgb);
                else hex.Text = $"#{displayedRgb:X6}";
            }
            else hex.Text = $"#{_annotationRgb:X6}";
        }

        void SetColour(uint rgb)
        {
            updating = true;
            displayedRgb = _annotationRgb = rgb;
            colour.Color = AnnotationColor(rgb);
            hex.Text = $"#{rgb:X6}";
            foreach (var (button, swatchRgb) in swatches) button.IsChecked = swatchRgb == rgb;
            updating = false;
            UpdateAnnotationStyle(sizeChanged: false);
        }
    }

    private void AddAnnotationSegments(string name, object[] choices, int selected, Action<int> change,
        string[]? descriptions = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            var choice = new RadioButton
            {
                Content = choices[i], IsChecked = i == selected,
                Style = (Style)FindResource(descriptions is null ? "AnnotationChoice" : "AnnotationSampleChoice"),
            };
            var caption = descriptions?[i] ?? (choices[i] as TextBlock)?.Text ?? choices[i].ToString();
            AutomationProperties.SetName(choice, $"{name} · {caption}");
            choice.ToolTip = caption;
            choice.Checked += (_, _) => change(index);
            row.Children.Add(choice);
        }
        AddAnnotationGroup(row);
    }

    private void AddAnnotationGroup(Panel row)
    {
        var group = new DockPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var divider = new Border { Width = 1, Height = 22, Margin = new Thickness(0, 0, 12, 0) };
        divider.SetResourceReference(BackgroundProperty, "Orbit.Stroke");
        group.Children.Add(divider);
        group.Children.Add(row);
        ToolOptions.Children.Add(group);
    }

    private void AddAnnotationHint(string text)
    {
        var note = Label(text);
        note.FontSize = 12.5;
        note.TextWrapping = TextWrapping.NoWrap;
        note.VerticalAlignment = VerticalAlignment.Center;
        note.SetResourceReference(ForegroundProperty, "Orbit.TextTertiary");
        var group = new StackPanel { Orientation = Orientation.Horizontal };
        group.Children.Add(note);
        AddAnnotationGroup(group);
    }

    private static Color AnnotationColor(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static Brush TextOn(Color colour) =>
        (.2126 * colour.ScR + .7152 * colour.ScG + .0722 * colour.ScB) > .179 ? Brushes.Black : Brushes.White;
}
