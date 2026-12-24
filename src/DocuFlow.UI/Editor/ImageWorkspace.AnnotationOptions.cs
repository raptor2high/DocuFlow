using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private const string TextGlyph = "\uE8D2";
    private const string LabelGlyph = "\uE8EC";
    private static readonly ToolVariant[] TextVariants =
    [
        new("Text", TextGlyph, "Text in a box", "T"),
        new("Label", LabelGlyph, "Text on a coloured background"),
    ];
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
    internal void SelectAnnotationMode(string mode) =>
        SelectAnnotationMode(TextVariants.First(variant => variant.Name == mode));

    private void SelectAnnotationMode(ToolVariant variant)
    {
        _annotationMode = variant.Name;
        ApplyToolVariant("Text", variant, "Choose Text or Label");
    }

    private void RenderAnnotationOptions(TextBlock title)
    {
        bool isText = _tool == "Text";
        title.Margin = new Thickness(0, 0, 10, 0);
        ToolOptions.Children.Add(title);

        var colour = new SolidColorBrush(AnnotationColor(_annotationRgb));
        AddAnnotationPalette(_annotationRgb, rgb =>
        {
            _annotationRgb = rgb;
            colour.Color = AnnotationColor(rgb);
            UpdateAnnotationStyle(sizeChanged: false);
        });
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
                letters.Foreground = FilledAnnotationInk(colour.Color);
                colour.Changed += (_, _) => letters.Foreground = FilledAnnotationInk(colour.Color);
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

    private void AddAnnotationPalette(uint selectedRgb, Action<uint> changeColour, (string Name, uint Rgb)[]? palette = null)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 9, 0),
        };
        var swatches = new List<(RadioButton Button, uint Rgb)>();
        var hex = new TextBox
        {
            Text = $"#{selectedRgb:X6}", Width = 86, Height = 32, MaxLength = 7,
            FontSize = 12.5, Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(8, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Enter a six-digit hex colour",
        };
        hex.SetResourceReference(BackgroundProperty, "Orbit.SurfaceBase");
        hex.SetResourceReference(BorderBrushProperty, "Orbit.Stroke");
        AutomationProperties.SetName(hex, "Custom hex colour");
        bool updating = false;
        uint displayedRgb = selectedRgb;
        foreach (var (name, rgb) in palette ?? AnnotationPalette)
        {
            var swatch = new RadioButton
            {
                Background = new SolidColorBrush(AnnotationColor(rgb)), IsChecked = rgb == selectedRgb,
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
            else if (e.Key == Key.Escape) { hex.Text = $"#{displayedRgb:X6}"; e.Handled = true; }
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
            else hex.Text = $"#{displayedRgb:X6}";
        }

        void SetColour(uint rgb)
        {
            updating = true;
            displayedRgb = rgb;
            hex.Text = $"#{rgb:X6}";
            foreach (var (button, swatchRgb) in swatches) button.IsChecked = swatchRgb == rgb;
            updating = false;
            changeColour(rgb);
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

    private TextBlock AddAnnotationHint(string text, string foreground = "Orbit.TextTertiary")
    {
        var note = Label(text);
        note.FontSize = 12.5;
        note.TextWrapping = TextWrapping.NoWrap;
        note.VerticalAlignment = VerticalAlignment.Center;
        note.SetResourceReference(ForegroundProperty, foreground);
        var group = new StackPanel { Orientation = Orientation.Horizontal };
        group.Children.Add(note);
        AddAnnotationGroup(group);
        return note;
    }

    private static Color AnnotationColor(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
