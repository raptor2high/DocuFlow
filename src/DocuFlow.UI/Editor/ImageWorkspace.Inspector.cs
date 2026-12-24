using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private readonly Dictionary<string, double> _adjustments = new();
    private bool _customResize;
    private string? _selectedLook;

    private static readonly (string Title, string Detail, string Glyph, QuickTool Tool)[] QuickTools =
    [
        ("Auto correct", "Fixes the light and colour in one click", "\uE945", QuickTool.AutoCorrect),
        ("Brightness and contrast", "Lighter, darker, more or less contrast", "\uE706", QuickTool.Brightness),
        ("Colour", "More or less colour, warmer or cooler", "\uE790", QuickTool.Colour),
        ("Crop", "Keep only the part you want", "\uE7A8", QuickTool.Crop),
        ("Rotate and flip", "Turn it the right way up", "\uE7AD", QuickTool.Rotate),
        ("Red eye removal", "Click on each red eye to fix it", "\uE890", QuickTool.RedEye),
        ("Resize", "Make the picture bigger or smaller", "\uE740", QuickTool.Resize),
        ("Make it smaller for email", "A smaller copy that sends easily", "\uE715", QuickTool.Email),
    ];

    private static readonly (string Title, string Detail, string Glyph)[] AiTools =
    [
        ("Remove background", "Isolate the subject on transparency", "\uEB9F"),
        ("White background", "Place the subject on white", "\uE91B"),
        ("Blur background", "Soften the scene behind the subject", "\uE890"),
        ("Make a sticker", "Outline the cutout", "\uE76D"),
        ("Magic eraser", "Fill in a selected area", "\uE75C"),
        ("Upscale 2×", "Double the image dimensions", "\uE8A3"),
        ("Upscale 4×", "Quadruple the image dimensions", "\uE8A3"),
        ("Blur faces", "Hide faces in a photo", "\uE77B"),
        ("Colourise a photo", "Add colour to a grayscale photo", "\uE790"),
    ];

    private static readonly (string Name, string Tint, bool Grey)[] LookCards =
    [
        ("Vivid", "#1AFF7466", false), ("Warm", "#30F4A75F", false),
        ("Cool", "#2F5A80F0", false), ("Golden hour", "#52F3B845", false),
        ("Teal and orange", "#3229BDB7", false), ("Fade", "#53B2AEAA", false),
        ("Moody", "#5034475B", false), ("Film 98", "#38C29B6E", false),
        ("Instant", "#45E2D8AE", false), ("Sepia", "#65B78D5B", true),
        ("Mono", "#00808080", true), ("B&W cinema", "#3F030509", true),
    ];

    private void RenderInspector()
    {
        _cropPresets.RemoveAll(item => item.Button.GroupName == "InspectorCropRatio");
        _inspectorCropApply = null;
        InspectorContent.Children.Clear();
        InspectorScroll.ScrollToTop();
        switch (_inspector)
        {
            case Inspector.Simple: RenderSimple(); break;
            case Inspector.Adjust: RenderAdjust(); break;
            case Inspector.Looks: RenderLooks(); break;
            case Inspector.AI:
                Section("On-device tools", "A preview of the AI tools planned for the Editor.");
                foreach (var (title, detail, glyph) in AiTools)
                    InspectorContent.Children.Add(ToolCard(title, detail, glyph));
                break;
            case Inspector.Layers:
                Section("Layers", "The original picture is the base layer.");
                foreach (var mark in CurrentAnnotations.Reverse())
                {
                    var glyph = mark.Kind switch
                    {
                        "Text" => TextGlyph,
                        "Label" => LabelGlyph,
                        _ when mark is PictureShape => ShapeVariants.First(variant => variant.Name == mark.Kind).Glyph,
                        _ when mark is PictureInk => PenVariants.First(variant => variant.Name == mark.Kind).Glyph,
                        _ => ArrowVariants.First(variant => variant.Name == mark.Kind).Glyph,
                    };
                    InspectorContent.Children.Add(ToolCard(mark.Kind, mark.Detail, glyph, () => SelectAnnotationLayer(mark)));
                }
                InspectorContent.Children.Add(ToolCard("Original picture", Dimensions, "\uEB9F"));
                break;
            case Inspector.History:
                Section("History", "Use Undo and Redo to step through the edits on this picture.");
                InspectorContent.Children.Add(ToolCard("Opened for preview", DocumentName, "\uE81C"));
                for (int i = 0; i < _revisionIndex; i++)
                {
                    var edit = _revisions[i];
                    InspectorContent.Children.Add(ToolCard(edit.Description, edit.Detail, edit.Crop is null ? LabelGlyph : "\uE7A8"));
                }
                break;
        }
    }

    private void RenderSimple()
    {
        if (_quickTool is not QuickTool tool)
        {
            var heading = Label("Edit this picture", "Orbit.Text.BodyStrong");
            heading.FontSize = 15.2;
            InspectorContent.Children.Add(heading);
            var caption = Label("Pick what you want to change. Your original picture is never changed.");
            caption.FontSize = 12.5;
            caption.LineHeight = 16.8;
            caption.Margin = new Thickness(0, 2.4, 0, 8);
            InspectorContent.Children.Add(caption);
            foreach (var (title, detail, glyph, target) in QuickTools)
                InspectorContent.Children.Add(ToolCard(title, detail, glyph, () => OpenQuickTool(target)));
            AddCopyActions();
            return;
        }

        InspectorContent.Children.Add(ActionButton("‹  All quick edits", CloseQuickTool));
        switch (tool)
        {
            case QuickTool.AutoCorrect:
                Section("Auto correct", "Preview automatic light and colour correction.");
                InspectorContent.Children.Add(ActionButton("Apply auto correction"));
                InspectorContent.Children.Add(ActionButton("Done", CloseQuickTool, primary: true));
                break;
            case QuickTool.Brightness:
                Section("Brightness and contrast", "Preview the adjustment controls.");
                AddSlider(InspectorContent, "Brightness");
                AddSlider(InspectorContent, "Contrast");
                AddAdjustmentActions();
                break;
            case QuickTool.Colour:
                Section("Colour", "Preview the saturation and temperature controls.");
                AddSlider(InspectorContent, "Colour amount", "Colour");
                AddSlider(InspectorContent, "Warmer or cooler", "Warmth");
                AddAdjustmentActions();
                break;
            case QuickTool.Crop:
                Section("Crop", "Drag over the part you want to keep. Adjust the sides or corners, then press Enter or choose Crop it.");
                var presets = BuildCropPresets(compact: true);
                presets.Margin = new Thickness(0, 0, 0, 8);
                InspectorContent.Children.Add(presets);
                _inspectorCropApply = ActionButton("Crop it", ApplyCrop, primary: true, glyph: "\uE7A8");
                InspectorContent.Children.Add(_inspectorCropApply);
                InspectorContent.Children.Add(ActionButton("Cancel", CloseQuickTool));
                SyncCropControls();
                break;
            case QuickTool.Rotate:
                Section("Rotate and flip", "Preview the orientation commands.");
                foreach (var label in new[] { "Rotate left", "Rotate right", "Flip left to right", "Flip upside down" })
                    InspectorContent.Children.Add(ActionButton(label));
                AddAdjustmentActions();
                break;
            case QuickTool.RedEye:
                Section("Red eye removal", "The correction tool will let you select each eye on the canvas.");
                AddAdjustmentActions();
                break;
            case QuickTool.Resize:
                RenderResize(custom: false);
                break;
            case QuickTool.Email:
                Section("Make it smaller for email", "Choose a preset for a smaller JPEG copy.");
                InspectorContent.Children.Add(ToolCard("For email", "Up to 1,280 pixels", "\uE715"));
                InspectorContent.Children.Add(ToolCard("For web pages", "Up to 1,024 pixels", "\uE774"));
                InspectorContent.Children.Add(ToolCard("For documents and printing", "Up to 2,048 pixels", "\uE749"));
                InspectorContent.Children.Add(ActionButton("Done", CloseQuickTool, primary: true));
                break;
        }
    }

    private void OpenQuickTool(QuickTool tool)
    {
        if (tool == QuickTool.Crop)
        {
            _quickTool = QuickTool.Crop;
            if (_tools["Crop"].IsChecked != true)
                _tools["Crop"].IsChecked = true;
            SelectInspector(Inspector.Simple);
            return;
        }
        if (tool == QuickTool.RedEye && _tools.TryGetValue(_tool, out var selected))
            selected.IsChecked = false;
        if (tool == QuickTool.RedEye)
            UpdateTool("Red eye removal");
        else
            _tools["Move"].IsChecked = true;
        _quickTool = tool;
        SelectInspector(Inspector.Simple);
    }

    private void CloseQuickTool()
    {
        _quickTool = null;
        _tools["Move"].IsChecked = true;
        if (_tool != "Move") UpdateTool("Move");
        RenderInspector();
    }

    private void AddAdjustmentActions()
    {
        InspectorContent.Children.Add(ActionButton("Done", CloseQuickTool, primary: true));
        AddCopyActions();
    }

    private void AddCopyActions()
    {
        var rule = new Border { Height = 0.8, Margin = new Thickness(0, 9.6, 0, 14.4) };
        rule.SetResourceReference(BackgroundProperty, "Orbit.Stroke");
        InspectorContent.Children.Add(rule);
        var undo = ActionButton("Undo", () => ChangeRevision(-1), glyph: "\uE7A7");
        undo.IsEnabled = _revisionIndex > 0;
        InspectorContent.Children.Add(undo);
        InspectorContent.Children.Add(ActionButton("Save a copy", () => OpenExport(saveCopy: true), primary: true, glyph: "\uE74E"));
        var note = Label("Save a copy keeps your original and saves the new one next to it, with \"(edited)\" in its name.");
        note.SetResourceReference(ForegroundProperty, "Orbit.TextTertiary");
        note.Margin = new Thickness(0, 1.6, 0, 0);
        InspectorContent.Children.Add(note);
    }

    private void RenderAdjust()
    {
        if (_customResize)
        {
            RenderResize(custom: true);
            return;
        }

        Section("Light and colour", "Explore the sliders for fine adjustments.");
        foreach (string label in new[] { "Brightness", "Contrast", "Colour", "Warmth", "Shadows", "Highlights" })
            AddSlider(InspectorContent, label);
        AddSlider(InspectorContent, "Sharpness", minimum: 0);
        AddSlider(InspectorContent, "Vignette", minimum: 0);
        var actions = new WrapPanel();
        actions.Children.Add(ActionButton("Auto-enhance"));
        actions.Children.Add(ActionButton("Reset", () =>
        {
            _adjustments.Clear();
            RenderInspector();
        }));
        InspectorContent.Children.Add(actions);
        Section("Image size", Dimensions);
        InspectorContent.Children.Add(ActionButton("Resize…", () =>
        {
            _customResize = true;
            RenderInspector();
        }));
    }

    private void RenderResize(bool custom)
    {
        Section("Resize", $"Current image · {Dimensions}");
        var options = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        var width = DimensionField("Width", _pixelWidth);
        var height = DimensionField("Height", _pixelHeight);
        void SetSize(int newWidth)
        {
            width.Text = newWidth.ToString();
            height.Text = Math.Max(1, Math.Round((double)newWidth / _pixelWidth * _pixelHeight)).ToString();
        }

        options.Children.Add(ActionButton("Half size", () => SetSize(Math.Max(1, _pixelWidth / 2))));
        if (custom)
        {
            options.Children.Add(ActionButton("1080 wide", () => SetSize(1080)));
            options.Children.Add(ActionButton("1920 wide", () => SetSize(1920)));
            options.Children.Add(ActionButton("Double", () => SetSize(_pixelWidth * 2)));
        }
        else options.Children.Add(ActionButton("800 wide", () => SetSize(800)));
        InspectorContent.Children.Add(options);
        InspectorContent.Children.Add(Label("Width × height (pixels)"));
        var fields = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 12) };
        fields.Children.Add(width);
        fields.Children.Add(height);
        InspectorContent.Children.Add(fields);
        InspectorContent.Children.Add(ActionButton("Resize"));
        InspectorContent.Children.Add(ActionButton(custom ? "Cancel" : "Done", () =>
        {
            if (custom)
            {
                _customResize = false;
                RenderInspector();
            }
            else CloseQuickTool();
        }, primary: true));
    }

    private static TextBox DimensionField(string label, int dimension)
    {
        var box = new TextBox { Text = dimension.ToString(), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 5, 0) };
        AutomationProperties.SetName(box, label);
        return box;
    }

    private void RenderLooks()
    {
        Section("Looks", "Preview the preset collection.");
        var cards = new UniformGrid { Columns = 2 };
        var gray = new FormatConvertedBitmap(_picture, PixelFormats.Gray8, null, 0);
        foreach (var (label, tint, grey) in LookCards)
        {
            var content = new StackPanel();
            var thumbnail = new Grid { Height = 71, ClipToBounds = true };
            thumbnail.Children.Add(new Image { Source = grey ? gray : _picture, Stretch = Stretch.UniformToFill });
            thumbnail.Children.Add(new Border { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(tint)) });
            content.Children.Add(thumbnail);
            var caption = Label(label);
            caption.Margin = new Thickness(5, 4, 5, 5);
            content.Children.Add(caption);
            var card = new RadioButton
            {
                Content = content,
                Style = (Style)FindResource("Orbit.Segment"),
                Margin = new Thickness(0, 0, 6, 6),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(3),
                IsChecked = _selectedLook == label,
            };
            AutomationProperties.SetName(card, label);
            card.Checked += (_, _) => _selectedLook = label;
            cards.Children.Add(card);
        }
        InspectorContent.Children.Add(cards);
    }

    private void Section(string heading, string detail)
    {
        var title = Label(heading, "Orbit.Text.BodyStrong");
        title.Margin = new Thickness(0, 3, 0, 3);
        InspectorContent.Children.Add(title);
        var caption = Label(detail);
        caption.Margin = new Thickness(0, 0, 0, 12);
        InspectorContent.Children.Add(caption);
    }

    private Button ToolCard(string title, string detail, string glyph, Action? click = null)
    {
        var row = new DockPanel();
        if (click is not null)
        {
            var arrow = Label("\uE76C", "Orbit.Glyph");
            arrow.FontSize = 12;
            arrow.Margin = new Thickness(8, 0, 2, 0);
            arrow.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.Add(arrow);
        }
        var icon = Label(glyph, "Orbit.Glyph");
        icon.FontSize = 20;
        var tile = new Border
        {
            Width = 40, Height = 40, Child = icon, Margin = new Thickness(0, 0, 14.4, 0),
            CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Center,
        };
        tile.SetResourceReference(BackgroundProperty, "Orbit.AccentSubtle");
        row.Children.Add(tile);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var heading = Label(title, "Orbit.Text.BodyStrong");
        heading.FontSize = 14.4;
        if (click is not null && title == "Auto correct")
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(heading);
            var crown = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0,2 L4,6 7,0 10,6 14,2 12,10 H2 Z M2,11 H12 V12 H2 Z"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0),
            };
            crown.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Orbit.TextPrimary");
            line.Children.Add(crown);
            text.Children.Add(line);
        }
        else text.Children.Add(heading);
        var caption = Label(detail);
        caption.FontSize = 12.5;
        caption.Margin = new Thickness(0, 1.6, 0, 0);
        text.Children.Add(caption);
        row.Children.Add(text);
        var button = ActionButton(title, click);
        button.Style = (Style)FindResource("InspectorToolRow");
        button.Margin = new Thickness(-9.6, 0, -9.6, 1.6);
        button.Content = row;
        AutomationProperties.SetName(button, title);
        return button;
    }

    private Button ActionButton(string label, Action? click = null, bool primary = false, string? glyph = null)
    {
        var button = new Button
        {
            Content = label,
            Style = (Style)FindResource(primary ? "Orbit.Button.Accent" : "InspectorAction"),
            IsEnabled = click is not null,
            Margin = new Thickness(0, 0, 6, 6),
        };
        if (glyph is not null)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Label(glyph, "Orbit.Glyph");
            icon.SetResourceReference(TextBlock.ForegroundProperty, primary ? "Orbit.OnAccent" : "Orbit.TextPrimary");
            icon.FontSize = 14;
            icon.Margin = new Thickness(0, 0, 6, 0);
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text = label });
            button.Content = content;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.Style = (Style)FindResource(primary ? "Orbit.Button.Accent" : "Orbit.Button.Standard");
            button.SetResourceReference(BackgroundProperty, primary ? "Orbit.Accent" : "Orbit.CardFillHover");
            button.SetResourceReference(ForegroundProperty, primary ? "Orbit.OnAccent" : "Orbit.TextPrimary");
            button.FontWeight = FontWeights.SemiBold;
            button.FontSize = 14.4;
            button.MinHeight = 46.4;
            button.Margin = new Thickness(0, 0, 0, 8);
            AutomationProperties.SetName(button, label);
        }
        if (click is not null) button.Click += (_, _) => click();
        else
        {
            button.ToolTip = "Available in a future Editor update.";
            ToolTipService.SetShowOnDisabled(button, true);
        }
        return button;
    }

    private void AddSlider(Panel panel, string label, string? key = null, double minimum = -100, double maximum = 100)
    {
        key ??= label;
        var slider = new Slider
        {
            Minimum = minimum, Maximum = maximum, Value = _adjustments.GetValueOrDefault(key),
            SmallChange = 1, LargeChange = 10, Margin = new Thickness(0, 4, 0, 12),
        };
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, _) => _adjustments[key] = slider.Value;
        var row = new DockPanel();
        var reading = Label("");
        reading.SetBinding(TextBlock.TextProperty, new Binding(nameof(Slider.Value)) { Source = slider, StringFormat = "0" });
        DockPanel.SetDock(reading, Dock.Right);
        row.Children.Add(reading);
        row.Children.Add(Label(label));
        panel.Children.Add(row);
        panel.Children.Add(slider);
    }
}
