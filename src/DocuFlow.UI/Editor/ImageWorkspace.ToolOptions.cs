using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private void RenderToolOptions()
    {
        ToolOptions.Children.Clear();
        const string moveHint = "Drag to move around the picture · Ctrl + wheel to zoom";
        CanvasStatus.Text = _tool == "Move" ? moveHint : _tool;
        var title = Label(_tool == "Move" ? "Move around" : _tool, "Orbit.Text.BodyStrong");
        title.FontSize = 13.44;
        title.Margin = new Thickness(0, 0, 12, 0);
        title.VerticalAlignment = VerticalAlignment.Center;
        if (_tool != "Move") ToolOptions.Children.Add(title);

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
                ToolOptions.Children.Add(ActionButton("Apply crop"));
                ToolOptions.Children.Add(ActionButton("Cancel", CloseQuickTool));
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
                AddPicker("Text size", ["16 pt", "24 pt", "32 pt", "48 pt"]);
                AddSwatches();
                break;
            case "Arrow":
                AddPicker("Arrow style", ["Arrow", "Double arrow", "Line"]);
                AddSwatches();
                break;
            case "Box":
                AddPicker("Shape", ["Box", "Circle", "Numbered step"]);
                AddSwatches();
                break;
            case "Blur":
                AddPicker("Mask style", ["Blur", "Pixelate", "Spotlight"]);
                break;
            case "Black":
                AddOptionNote("Solid mask");
                break;
            case "Pen":
                AddSwatches();
                AddPicker("Brush size", ["2 px", "4 px", "8 px", "16 px"]);
                break;
            case "Eraser":
                AddPicker("Eraser", ["Erase drawing", "Magic eraser"]);
                break;
        }
    }

    private void AddCropChoices(Panel target)
    {
        var options = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (label, ratio) in new (string, double?)[]
        {
            ("Free", null), ("1:1", 1), ("4:5", 4d / 5), ("16:9", 16d / 9),
            ("9:16", 9d / 16), ("4:3", 4d / 3), ("3:2", 3d / 2),
        })
        {
            var item = new RadioButton
            {
                Content = label,
                IsChecked = _cropRatio == ratio,
                Style = (Style)FindResource("Orbit.Segment"),
                Padding = new Thickness(8, 4, 8, 4),
            };
            item.Checked += (_, _) => SetCropRatio(ratio);
            options.Children.Add(item);
        }
        target.Children.Add(options);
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
