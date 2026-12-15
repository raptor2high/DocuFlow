using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Editor;

public partial class ImageExportPreviewWindow : Window
{
    internal ImageExportPreviewWindow(string name, BitmapSource picture, int width, int height)
    {
        InitializeComponent();
        Heading.Text = $"Export · {name}";
        ExportPicture.Source = picture;
        Quality.ValueChanged += (_, _) => QualityLabel.Text = $"Quality · {Quality.Value:0}%";
        foreach (var (format, detail, quality) in new (string, string, bool)[]
        {
            ("JPG", "Compressed format for photos.", true),
            ("PNG", "Lossless format with transparency.", false),
            ("WebP", "Compressed format for the web.", true),
            ("GIF", "Indexed colour format.", false),
            ("BMP", "Uncompressed bitmap.", false),
            ("TIFF", "Image format for print and archival workflows.", false),
        })
        {
            AddChoice(Formats, format, format == "JPG", () =>
            {
                FormatHint.Text = detail;
                QualityRow.Visibility = quality ? Visibility.Visible : Visibility.Collapsed;
            });
        }

        foreach (var (label, factor) in new[] { ("Full", 1d), ("75%", 0.75), ("Half", 0.5), ("Quarter", 0.25) })
        {
            AddChoice(Sizes, label, factor == 1, () =>
                OutputSize.Text = $"Output dimensions · {Math.Max(1, Math.Round(width * factor)):N0} × {Math.Max(1, Math.Round(height * factor)):N0} px");
        }
    }

    private void AddChoice(Panel panel, string label, bool selected, Action change)
    {
        var choice = new RadioButton
        {
            Content = label, Style = (Style)FindResource("Orbit.Segment"),
            Margin = new Thickness(0, 3, 3, 0), Padding = new Thickness(8, 4, 8, 4),
        };
        choice.Checked += (_, _) => change();
        panel.Children.Add(choice);
        choice.IsChecked = selected;
    }
}
