using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocuFlow.Conversion;
using DocuFlow.Conversion.Imaging;
using DocuFlow.Core;
using Microsoft.Win32;

namespace DocuFlow.UI.Editor;

public partial class ImageExportPreviewWindow : Window
{
    private readonly string _name;
    private readonly string? _source;
    private readonly Func<BitmapSource> _renderFullImage;
    private readonly BitmapSource _preview;
    private readonly int _width;
    private readonly int _height;
    private readonly DispatcherTimer _estimateTimer;
    private readonly Dictionary<ImageFormat, RadioButton> _formatChoices = [];
    private ImageFormat _format = WicImageCodec.Jpg;
    private double _factor = 1;
    private bool _saving;
    private bool _closed;
    private bool _estimating;
    private int _estimateVersion;

    internal string? SavedPath { get; private set; }

    internal ImageExportPreviewWindow(string name, BitmapSource preview, int width, int height,
        string? source, Func<BitmapSource> renderFullImage)
    {
        _name = name;
        _source = source;
        _renderFullImage = renderFullImage;
        _preview = preview;
        _width = width;
        _height = height;
        InitializeComponent();
        Heading.Text = $"Export · {name}";
        ExportPicture.Source = preview;
        SaveNextButton.IsEnabled = source is not null;
        if (source is null) SaveNextButton.Visibility = Visibility.Collapsed;
        _estimateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _estimateTimer.Tick += OnEstimateTick;
        Quality.ValueChanged += (_, _) =>
        {
            QualityLabel.Text = $"Quality · {Quality.Value:0}%";
            UpdateOutput();
        };

        foreach (var (format, detail, quality) in new (ImageFormat, string, bool)[]
        {
            (WicImageCodec.Jpg, "Compressed format for photos.", true),
            (WicImageCodec.Png, "Lossless format with transparency.", false),
            (WicImageCodec.Webp, "Compressed format for the web.", true),
            (WicImageCodec.Gif, "Indexed colour format.", false),
            (WicImageCodec.Bmp, "Uncompressed bitmap.", false),
            (WicImageCodec.Tiff, "Lossless format for print and archival workflows.", false),
        })
        {
            _formatChoices[format] = AddChoice(Formats, format.Name, "ExportFormat", format == _format, () =>
            {
                _format = format;
                FormatHint.Text = detail;
                QualityRow.Visibility = quality ? Visibility.Visible : Visibility.Collapsed;
                UpdateOutput();
            });
        }
        foreach (var (label, factor) in new[] { ("Full", 1d), ("75%", 0.75), ("Half", 0.5), ("Quarter", 0.25) })
        {
            AddChoice(Sizes, label, "ExportSize", factor == 1, () =>
            {
                _factor = factor;
                UpdateOutput();
            });
        }
    }

    private (int Width, int Height) OutputDimensions =>
        (Math.Max(1, (int)Math.Round(_width * _factor)), Math.Max(1, (int)Math.Round(_height * _factor)));

    private void UpdateOutput()
    {
        var (width, height) = OutputDimensions;
        OutputSize.Text = $"Output dimensions · {width:N0} × {height:N0} px";
        OutputStatus.Text = "Estimating file size…";
        ++_estimateVersion;
        _estimateTimer.Stop();
        _estimateTimer.Start();
    }

    private async void OnEstimateTick(object? sender, EventArgs e)
    {
        if (_estimating) return;
        _estimateTimer.Stop();
        if (_closed || _saving) return;
        int version = _estimateVersion;
        var (width, height) = OutputDimensions;
        var format = _format;
        int quality = (int)Quality.Value;
        string status;
        _estimating = true;
        try
        {
            long bytes = 0;
            await StaWorker.RunAsync(() =>
            {
                // Estimate from the preview, using the output dimensions when they fit within it.
                double scale = Math.Min(1, Math.Min((double)_preview.PixelWidth / width, (double)_preview.PixelHeight / height));
                int previewWidth = Math.Max(1, (int)Math.Round(width * scale));
                int previewHeight = Math.Max(1, (int)Math.Round(height * scale));
                var sized = ResizeIfNeeded(_preview, previewWidth, previewHeight);
                using var stream = new MemoryStream();
                WicImageCodec.Encode(sized, format, stream, quality);
                bytes = (long)Math.Round(stream.Length * ((double)width * height / ((double)previewWidth * previewHeight)));
            }, "DocuFlow export estimate");
            status = bytes >= 1024 * 1024 ? $"Approx. {bytes / (1024d * 1024):0.0} MB" :
                bytes >= 1024 ? $"Approx. {bytes / 1024d:0.#} KB" : $"Approx. {bytes} bytes";
        }
        catch (Exception error) when (IsImageError(error))
        {
            status = "File size estimate unavailable.";
        }
        finally { _estimating = false; }
        if (!_closed && !_saving && version == _estimateVersion) OutputStatus.Text = status;
    }

    internal void StartSaveCopy(bool closeIfPickerCancelled = false)
    {
        var format = _source is null ? WicImageCodec.Png : WicImageCodec.FormatOf(_source);
        if (format is not null && _formatChoices.TryGetValue(format, out var choice)) choice.IsChecked = true;
        else _formatChoices[WicImageCodec.Png].IsChecked = true;
        Loaded += async (_, _) =>
        {
            if (_source is not null) await SaveAsync(_source, "edited");
            else await SaveAsAsync(closeIfPickerCancelled);
        };
    }

    private async void OnSaveNext(object sender, RoutedEventArgs e)
    {
        if (_source is not null) await SaveAsync(_source, "edited");
    }

    private async void OnSaveAs(object sender, RoutedEventArgs e) => await SaveAsAsync();

    private async Task SaveAsAsync(bool closeIfPickerCancelled = false)
    {
        if (_saving) return;
        var picker = new SaveFileDialog
        {
            Title = "Save a copy",
            FileName = $"{Path.GetFileNameWithoutExtension(_name)} (edited){_format.Extension}",
            DefaultExt = _format.Extension,
            AddExtension = true,
            Filter = $"{_format.Name} image|*{_format.Extension}",
            OverwritePrompt = false, // SafeOutput always chooses a new name when the path already exists.
        };
        if (picker.ShowDialog(this) == true) await SaveAsync(picker.FileName, suffix: null);
        else if (closeIfPickerCancelled) DialogResult = false;
    }

    private async Task SaveAsync(string path, string? suffix)
    {
        if (_saving) return;
        _saving = true;
        SaveNextButton.IsEnabled = SaveAsButton.IsEnabled = false;
        Formats.IsEnabled = Sizes.IsEnabled = Quality.IsEnabled = false;
        var (width, height) = OutputDimensions;
        var format = _format;
        int quality = (int)Quality.Value;
        OutputStatus.Text = "Saving the edited copy…";
        try
        {
            string? savedPath = null;
            await StaWorker.RunAsync(() =>
            {
                var picture = ResizeIfNeeded(_renderFullImage(), width, height);
                savedPath = WriteCopy(picture, path, format, suffix, quality);
            }, "DocuFlow save edited picture");
            _saving = false;
            SavedPath = savedPath;
            DialogResult = true;
        }
        catch (Exception error) when (IsImageError(error))
        {
            _saving = false;
            SaveNextButton.IsEnabled = _source is not null;
            SaveAsButton.IsEnabled = Formats.IsEnabled = Sizes.IsEnabled = Quality.IsEnabled = true;
            OutputStatus.Text = "Couldn’t save the copy. Try a different folder, format, or size.";
        }
    }

    private static string WriteCopy(BitmapSource picture, string path, ImageFormat format, string? suffix, int quality) =>
        SafeOutput.Write(path, new OutputOptions(), format.Extension, suffix,
            stream => WicImageCodec.Encode(picture, format, stream, quality),
            temp => ReadDimensions(temp) == (picture.PixelWidth, picture.PixelHeight) ? null :
                "The encoded image has unexpected dimensions.");

    private static (int Width, int Height) ReadDimensions(string path)
    {
        using var stream = File.OpenRead(path);
        try
        {
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            return (frame.PixelWidth, frame.PixelHeight);
        }
        catch (Exception error) when (error is NotSupportedException or FileFormatException or COMException)
        {
            var webp = WebpCodec.TryDecode(path) ?? throw new IOException("Could not verify the encoded picture.", error);
            return (webp.PixelWidth, webp.PixelHeight);
        }
    }

    private static BitmapSource ResizeIfNeeded(BitmapSource image, int width, int height) =>
        image.PixelWidth == width && image.PixelHeight == height ? image : WicImageCodec.Resize(image, width, height);

    private static bool IsImageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
        or NotSupportedException or COMException or FormatException or OutOfMemoryException;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_saving) e.Cancel = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _estimateTimer.Stop();
        base.OnClosed(e);
    }

    private RadioButton AddChoice(Panel panel, string label, string group, bool selected, Action change)
    {
        var choice = new RadioButton
        {
            Content = label, GroupName = group, Style = (Style)FindResource("Orbit.Segment"),
            Margin = new Thickness(0, 3, 3, 0),
        };
        choice.Checked += (_, _) => change();
        panel.Children.Add(choice);
        choice.IsChecked = selected;
        return choice;
    }
}
