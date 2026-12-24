using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private const string ArrowGlyph = "\uE72A";
    private const string BoxGlyph = "\uE003";
    private const string PenGlyph = "\uE70F";
    private const string HighlighterPenTool = "Highlighter pen";
    private const uint DrawingRed = 0xE8453C;
    private static readonly ToolVariant[] ArrowVariants =
    [
        new("Arrow", ArrowGlyph, "Drag to point at something", "A"),
        new("Line", "\uE738", "Drag to draw a straight line", "L"),
        new("Double arrow", "\uE8AB", "Drag: an arrow with a head at each end"),
    ];
    private static readonly ToolVariant[] ShapeVariants =
    [
        new("Box", BoxGlyph, "Drag to frame something", "U"),
        new("Circle", "\uEA3A", "Drag to circle something", "O"),
        new("Highlight", "\uE7E6", "Drag over text to highlight it, like a marker"),
        new("Filled box", "\uEA3B", "Drag: a solid box in the colour you pick"),
        new(StepsTool, "\uE8FD", "Click to drop 1, 2, 3... one after another", "N"),
    ];
    private static readonly ToolVariant[] PenVariants =
    [
        new("Pen", PenGlyph, "Draw freely", "P"),
        new(HighlighterPenTool, "\uED63", "Draw freely with a see-through marker", "M"),
    ];
    private static readonly (string Name, uint Rgb)[] DrawingPalette =
    [
        ("Red", DrawingRed), ("Orange", 0xFF8A3D), ("Yellow", 0xFFD84D), ("Green", 0x1E9E5A),
        ("Blue", 0x0A64E0), ("Magenta", 0xD6409F), ("White", 0xFFFFFF), ("Black", 0x000000),
    ];

    private ToolVariant _arrowMode = ArrowVariants[0];
    private uint _arrowRgb = DrawingRed;
    private int _arrowSize = 1;
    private ToolVariant _shapeMode = ShapeVariants[0];
    private uint _shapeRgb = DrawingRed;
    private int _shapeSize = 1;
    private ToolVariant _penMode = PenVariants[0];
    private uint _penRgb = DrawingRed;
    private int _penSize = 1;
    private TextBlock? _stepIndicator;
    private string StepIndicatorText => $"Next: {NextStepNumber}";

    internal void SelectArrowMode(string mode) =>
        SelectArrowMode(ArrowVariants.First(variant => variant.Name == mode));

    private void SelectArrowMode(ToolVariant variant)
    {
        _arrowMode = variant;
        ApplyToolVariant("Arrow", variant, "Choose Arrow, Line or Double arrow",
            variant.Name == "Double arrow" ? "Both" : variant.Name);
    }

    internal void SelectShapeMode(string shortcut) =>
        SelectShapeMode(ShapeVariants.First(variant => variant.Shortcut == shortcut));

    private void SelectShapeMode(ToolVariant variant)
    {
        _shapeMode = variant;
        string caption = variant.Name switch
        {
            "Highlight" => "Marker",
            "Filled box" => "Filled",
            StepsTool => "Steps",
            _ => variant.Name,
        };
        ApplyToolVariant("Box", variant, "Choose a shape tool", caption);
    }

    internal void SelectPenMode(string shortcut) =>
        SelectPenMode(PenVariants.First(variant => variant.Shortcut == shortcut));

    private void SelectPenMode(ToolVariant variant)
    {
        _penMode = variant;
        ApplyToolVariant("Pen", variant, "Choose Pen or Highlighter pen",
            variant.Name == HighlighterPenTool ? "Marker" : variant.Name);
    }

    private void RenderToolOptions()
    {
        ToolOptions.Children.Clear();
        _stepIndicator = null;
        const string moveHint = "Drag to move around the picture · Ctrl + wheel to zoom";
        CanvasStatus.Text = _tool switch
        {
            "Move" => moveHint,
            "Crop" => CropHint,
            "Text" => "Drag a box and type · Enter to place · Drag to move · Use handles to resize · Double-click to edit",
            "Label" => "Click to type · Enter to place · Drag to move · Double-click to edit",
            "Arrow" or "Line" or "Double arrow" => _arrowMode.Description,
            "Box" or "Circle" or "Highlight" or "Filled box" or StepsTool => _shapeMode.Description,
            "Pen" or HighlighterPenTool => _penMode.Description,
            _ => _tool,
        };
        var title = Label(_tool == "Move" ? "Move around" : _tool, "Orbit.Text.BodyStrong");
        title.FontSize = 13.44;
        title.Margin = new Thickness(0, 0, 12, 0);
        title.VerticalAlignment = VerticalAlignment.Center;
        if (_tool is not ("Move" or "Crop" or "Text" or "Label")) ToolOptions.Children.Add(title);

        switch (_tool)
        {
            case "Move":
                // Keep the heading and divider together when the hint wraps in a restored window.
                var instructions = new DockPanel();
                title.Margin = new Thickness(0, 3.2, 0, 0);
                instructions.Children.Add(title);
                var divider = new Border { Width = 1, Height = 22.4, Margin = new Thickness(28.8, 0, 14, 0) };
                divider.SetResourceReference(BackgroundProperty, "Orbit.Stroke");
                instructions.Children.Add(divider);
                var hint = Label(moveHint, "Orbit.Text.Body");
                hint.FontSize = 13.44;
                hint.Margin = new Thickness(0, 3.2, 0, 0);
                hint.SetResourceReference(ForegroundProperty, "Orbit.TextTertiary");
                hint.VerticalAlignment = VerticalAlignment.Center;
                instructions.Children.Add(hint);
                ToolOptions.Children.Add(instructions);
                break;
            case "Crop":
                RenderCropOptions(title);
                break;
            case "Red eye removal":
                ToolOptions.Children.Add(ActionButton("Done", CloseQuickTool));
                break;
            case "Pixel":
                AddPicker("Pixel tool", ["Pencil", "See-through brush", "Fill", "Colour picker"]);
                AddSwatches();
                AddPicker("Brush size", ["1 px", "2 px", "4 px", "8 px", "16 px"]);
                AddOpacity();
                break;
            case "Text":
            case "Label":
                RenderAnnotationOptions(title);
                break;
            case "Arrow":
            case "Line":
            case "Double arrow":
                AddAnnotationPalette(_arrowRgb, rgb => _arrowRgb = rgb, DrawingPalette);
                AddAnnotationSegments("Stroke size", ["S", "M", "L", "XL"], _arrowSize, index => _arrowSize = index);
                AddAnnotationHint(_arrowMode.Description);
                break;
            case "Box":
            case "Circle":
            case "Highlight":
            case "Filled box":
            case StepsTool:
                AddAnnotationPalette(_shapeRgb, rgb => _shapeRgb = rgb, DrawingPalette);
                AddAnnotationSegments("Size", ["S", "M", "L", "XL"], _shapeSize, index => _shapeSize = index);
                if (_tool == StepsTool) _stepIndicator = AddAnnotationHint(StepIndicatorText, "Orbit.TextSecondary");
                AddAnnotationHint(_shapeMode.Description);
                break;
            case "Blur":
                AddPicker("Mask style", ["Blur", "Pixelate", "Spotlight"]);
                break;
            case "Black":
                AddOptionNote("Solid mask");
                break;
            case "Pen":
            case HighlighterPenTool:
                AddAnnotationPalette(_penRgb, rgb => _penRgb = rgb, DrawingPalette);
                AddAnnotationSegments("Brush size", ["S", "M", "L", "XL"], _penSize, index => _penSize = index);
                AddAnnotationHint(_penMode.Description);
                break;
            case "Eraser":
                AddPicker("Eraser", ["Erase drawing", "Magic eraser"]);
                break;
        }
    }

    private void RenderCropOptions(TextBlock title)
    {
        var presets = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 2, 14, 2),
        };
        var icon = Label("\uE7A8", "Orbit.Glyph");
        icon.Margin = new Thickness(0, 0, 8, 0);
        icon.SetResourceReference(ForegroundProperty, "Orbit.AccentText");
        presets.Children.Add(icon);
        presets.Children.Add(title);
        var options = BuildCropPresets();
        var host = new Border { Style = (Style)FindResource("Orbit.SegmentHost"), Child = options };
        presets.Children.Add(host);
        ToolOptions.Children.Add(presets);

        var straightening = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 2, 14, 2),
        };
        var straighten = Label("Straighten");
        straighten.VerticalAlignment = VerticalAlignment.Center;
        straightening.Children.Add(straighten);
        var slider = new Slider
        {
            Minimum = -45, Maximum = 45, TickFrequency = 0.5, IsSnapToTickEnabled = true,
            IsMoveToPointEnabled = true, SmallChange = 0.5, LargeChange = 5, Width = 140,
            Value = CropRotation.Angle, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0),
        };
        AutomationProperties.SetName(slider, "Straighten angle");
        straightening.Children.Add(slider);
        var angle = Label($"{slider.Value:+0.#;-0.#;0}°", "Orbit.Text.BodyStrong");
        angle.MinWidth = 45;
        angle.VerticalAlignment = VerticalAlignment.Center;
        straightening.Children.Add(angle);
        slider.ValueChanged += (_, e) =>
        {
            SetCropAngle(e.NewValue);
            angle.Text = $"{e.NewValue:+0.#;-0.#;0}°";
        };
        ToolOptions.Children.Add(straightening);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2),
        };
        _cropApply = ActionButton("Crop it", ApplyCrop, primary: true);
        _cropApply.Margin = new Thickness(0, 0, 6, 0);
        actions.Children.Add(_cropApply);
        var cancel = new Button
        {
            Content = "Cancel",
            Style = (Style)FindResource("Orbit.Button.Subtle"),
        };
        cancel.Click += (_, _) => { CloseQuickTool(); CanvasViewport.Focus(); };
        actions.Children.Add(cancel);
        ToolOptions.Children.Add(actions);
    }

    private Panel BuildCropPresets(bool compact = false)
    {
        Panel options = compact ? new WrapPanel() : new StackPanel { Orientation = Orientation.Horizontal };
        var choices = compact
            ? new (string Label, double? Ratio)[] { ("Any shape", null), ("Square", 1), ("4:3", 4d / 3), ("16:9", 16d / 9) }
            : [("Free", null), ("Square", 1), ("4:5", 4d / 5), ("16:9", 16d / 9),
               ("9:16", 9d / 16), ("4:3", 4d / 3), ("3:2", 3d / 2)];
        string group = compact ? "InspectorCropRatio" : "ToolbarCropRatio";
        foreach (var (label, ratio) in choices)
        {
            var item = new RadioButton
            {
                GroupName = group,
                Content = label,
                IsChecked = _cropRatio == ratio,
                Style = (Style)FindResource("Orbit.Segment"),
            };
            item.Checked += (_, _) => SetCropRatio(ratio);
            options.Children.Add(item);
            _cropPresets.Add((item, ratio));
        }
        return options;
    }

    private void AddOptionNote(string note)
    {
        var text = Label(note);
        text.VerticalAlignment = VerticalAlignment.Center;
        ToolOptions.Children.Add(text);
    }

    private void AddPicker(string name, string[] items)
    {
        var picker = new ComboBox
        {
            ItemsSource = items, SelectedIndex = 0, MinWidth = 78,
            Margin = new Thickness(0, 0, 8, 4), VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(picker, name);
        ToolOptions.Children.Add(picker);
    }

    private void AddSwatches()
    {
        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
        foreach (var (name, color) in new (string, Color)[]
        {
            ("Red", Colors.Tomato), ("Orange", Colors.Orange), ("Yellow", Colors.Gold), ("Green", Colors.MediumSeaGreen),
            ("Blue", Colors.CornflowerBlue), ("White", Colors.White), ("Black", Colors.Black),
        })
        {
            var dot = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(color) };
            var item = new RadioButton
            {
                Content = dot, IsChecked = name == "Red", ToolTip = name, Padding = new Thickness(6),
                Style = (Style)FindResource("Orbit.Segment"),
            };
            AutomationProperties.SetName(item, name);
            swatches.Children.Add(item);
        }
        ToolOptions.Children.Add(swatches);
    }

    private void AddOpacity()
    {
        var opacity = new StackPanel { Orientation = Orientation.Horizontal };
        var label = Label("Opacity");
        label.VerticalAlignment = VerticalAlignment.Center;
        opacity.Children.Add(label);
        var slider = new Slider
        {
            Minimum = 0, Maximum = 100, Value = 100, Width = 82, SmallChange = 1, LargeChange = 10,
            Margin = new Thickness(7, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(slider, "Pixel opacity");
        opacity.Children.Add(slider);
        var reading = Label("100%");
        reading.VerticalAlignment = VerticalAlignment.Center;
        opacity.Children.Add(reading);
        slider.ValueChanged += (_, _) => reading.Text = $"{slider.Value:0}%";
        ToolOptions.Children.Add(opacity);
    }
}
