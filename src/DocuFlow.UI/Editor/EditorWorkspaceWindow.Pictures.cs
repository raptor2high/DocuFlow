using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using DocuFlow.Conversion.Imaging;

namespace DocuFlow.UI.Editor;

public partial class EditorWorkspaceWindow
{
    private static readonly string[] PreviewExtensions =
        [".jpg", ".jpeg", ".jfif", ".png", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".heic", ".avif"];

    private readonly List<ImageWorkspace> _openPictures = [];
    private ImageWorkspace? _activePicture;
    private bool _isLoadingPicture;
    private bool _isClosed;
    private bool _confirmingPictureClose;

    private void OnOpenPicture(object sender, RoutedEventArgs e) => OpenPicture();
    private void OnPictureExport(object sender, RoutedEventArgs e) => _activePicture?.ShowExport();

    private async void OpenPicture()
    {
        if (_isLoadingPicture) return;
        var picker = new OpenFileDialog
        {
            Title = "Open a picture",
            Filter = $"Pictures|{string.Join(';', PreviewExtensions.Select(extension => "*" + extension))}|All files|*.*",
            CheckFileExists = true,
        };
        if (picker.ShowDialog(this) == true) await OpenPictureAsync(picker.FileName);
    }

    private async void OnOpenSamplePicture(object sender, RoutedEventArgs e) => await OpenPictureAsync(null);

    private static string? PictureDropPath(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } files) return null;
        return PreviewExtensions.Contains(Path.GetExtension(files[0]), StringComparer.OrdinalIgnoreCase) ? files[0] : null;
    }

    private void OnPictureDragOver(object sender, DragEventArgs e)
    {
        e.Effects = !_isLoadingPicture && (e.AllowedEffects & DragDropEffects.Copy) != 0 && PictureDropPath(e.Data) is not null
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnPictureDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (_isLoadingPicture || (e.AllowedEffects & DragDropEffects.Copy) == 0 || PictureDropPath(e.Data) is not string path) return;
        e.Effects = DragDropEffects.Copy;
        await OpenPictureAsync(path);
    }

    private async Task OpenPictureAsync(string? path)
    {
        if (_isLoadingPicture) return;
        var existing = _openPictures.Find(picture => string.Equals(picture.FilePath, path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            ShowPicture(existing);
            return;
        }

        _isLoadingPicture = true;
        string name = path is null ? "Bicycle · sample.jpg" : Path.GetFileName(path);
        PictureInput input;
        try
        {
            input = path is null
                ? ReadSample()
                : await Task.Run(() => ReadPreview(File.ReadAllBytes(path)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      NotSupportedException or COMException or ArgumentException or
                                      FormatException or InvalidOperationException or OutOfMemoryException)
        {
            if (!_isClosed)
                MessageBox.Show(this, $"DocuFlow couldn't preview {name}. Choose an image that Windows can open.",
                    "Open picture", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        finally
        {
            _isLoadingPicture = false;
        }

        if (_isClosed) return;
        var picture = new ImageWorkspace(name, input.Preview, input.Width, input.Height, path, input.LoadOriginal);
        picture.PictureStateChanged += RebuildPictureTabs;
        _openPictures.Add(picture);
        ShowPicture(picture);
    }

    private sealed record PictureInput(BitmapSource Preview, int Width, int Height, Func<BitmapSource> LoadOriginal);

    private static PictureInput ReadSample()
    {
        var uri = new Uri("pack://application:,,,/DocuFlow.UI;component/Assets/editor-sample-bicycle.jpg");
        using var stream = Application.GetResourceStream(uri)?.Stream ?? throw new FileNotFoundException("Editor sample photo.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return ReadPreview(bytes.ToArray());
    }

    private static PictureInput ReadPreview(byte[] encoded)
    {
        const int maxPreviewEdge = 1800;
        using var stream = new MemoryStream(encoded, writable: false);
        if (encoded.Length >= 12 && encoded.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
            encoded.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            BitmapSource DecodeWebp()
            {
                using var source = new MemoryStream(encoded, writable: false);
                return WebpCodec.TryDecode(source) ?? throw new InvalidDataException("Could not decode the WebP picture.");
            }
            var original = DecodeWebp();
            var dimensions = WicImageCodec.FitLongSide(original.PixelWidth, original.PixelHeight, maxPreviewEdge);
            return dimensions is { } size
                ? new PictureInput(WicImageCodec.Resize(original, size.W, size.H), original.PixelWidth, original.PixelHeight, DecodeWebp)
                : new PictureInput(original, original.PixelWidth, original.PixelHeight, () => original);
        }
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        int width = frame.PixelWidth;
        int height = frame.PixelHeight;
        int orientation = WicImageCodec.Orientation(frame);
        BitmapSource Decode(int maxEdge)
        {
            using var source = new MemoryStream(encoded, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = source;
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (width >= height && width > maxEdge) image.DecodePixelWidth = maxEdge;
            if (height > width && height > maxEdge) image.DecodePixelHeight = maxEdge;
            image.EndInit();
            BitmapSource upright = WicImageCodec.OrientationTransform(orientation) is { } transform
                ? new TransformedBitmap(image, transform) : image;
            upright.Freeze();
            return upright;
        }
        var preview = Decode(maxPreviewEdge);
        // Keep the encoded source for export so changes made to the file on disk cannot alter the crop.
        return new PictureInput(preview, orientation >= 5 ? height : width, orientation >= 5 ? width : height,
            width > maxPreviewEdge || height > maxPreviewEdge ? () => Decode(int.MaxValue) : () => preview);
    }

    private void ShowPicture(ImageWorkspace? picture)
    {
        if (_startupAnimation is not null) FinishStartup();
        _activePicture?.FinishPendingAnnotation();
        _activePicture?.ShowBefore(false);
        _activePicture = picture;
        PictureWorkspace.Content = picture;
        HomeWorkspace.Visibility = picture is null ? Visibility.Visible : Visibility.Collapsed;
        PictureWorkspace.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
        PictureExport.Visibility = PictureWorkspace.Visibility;
        PictureTabs.Visibility = _openPictures.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Title = picture is null ? "DocuFlow Editor" : $"{picture.DocumentName} · DocuFlow Editor";
        RebuildPictureTabs();
    }

    private void RebuildPictureTabs()
    {
        PictureTabItems.Children.Clear();
        foreach (var picture in _openPictures)
        {
            bool active = ReferenceEquals(_activePicture, picture);
            var row = new DockPanel();
            var tab = new Border
            {
                Child = row, BorderThickness = new Thickness(1, 0, 1, 0), MinHeight = 36,
            };
            tab.SetResourceReference(Border.BackgroundProperty, active ? "Orbit.SurfaceBase" : "Orbit.Surface");
            tab.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
            if (active)
            {
                var indicator = new Border { Height = 1.6 };
                indicator.SetResourceReference(Border.BackgroundProperty, "Orbit.Accent");
                DockPanel.SetDock(indicator, Dock.Top);
                row.Children.Add(indicator);
            }
            var select = new Button
            {
                Content = new TextBlock
                {
                    Text = picture.HasUnsavedChanges ? $"{picture.DocumentName}  •" : picture.DocumentName,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                Style = (Style)FindResource("Orbit.Button.Subtle"), FontSize = 13.6,
                MaxWidth = 185, Padding = new Thickness(14.4, 0, 3.2, 0),
                ToolTip = picture.DocumentName,
            };
            AutomationProperties.SetName(select, $"Show {picture.DocumentName}");
            select.Click += (_, _) => ShowPicture(picture);
            var close = new Button
            {
                Content = new TextBlock { Text = "\uE711", Style = (Style)FindResource("Orbit.Glyph"), FontSize = 12.8 },
                Style = (Style)FindResource("Orbit.Button.Subtle"),
                Width = 32, Padding = new Thickness(0), ToolTip = $"Close {picture.DocumentName}",
            };
            AutomationProperties.SetName(close, $"Close {picture.DocumentName}");
            close.Click += (_, _) => ClosePicture(picture);
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
            row.Children.Add(select);
            PictureTabItems.Children.Add(tab);
        }
        var open = new Button
        {
            Content = new TextBlock { Text = "\uE710", Style = (Style)FindResource("Orbit.Glyph"), FontSize = 14.4 },
            Style = (Style)FindResource("Orbit.Button.Subtle"),
            Width = 44, Padding = new Thickness(0, 0, 0, 3.2), ToolTip = "Open a picture",
        };
        AutomationProperties.SetName(open, "Open a picture in a new tab");
        open.Click += OnOpenPicture;
        PictureTabItems.Children.Add(open);
    }

    private void CloseActivePicture()
    {
        if (_activePicture is not null) ClosePicture(_activePicture);
    }

    private bool ConfirmPictureClose(ImageWorkspace picture)
    {
        if (_confirmingPictureClose) return false;
        picture.FinishPendingAnnotation();
        if (!picture.HasUnsavedChanges) return true;

        _confirmingPictureClose = true;
        try
        {
            var dialog = new SaveChangesWindow(this, picture.DocumentName, picture.FilePath is not null);
            if (dialog.ShowDialog() != true) return false;
            return dialog.Selection switch
            {
                SaveChangesWindow.Choice.Discard => true,
                SaveChangesWindow.Choice.Save => picture.SaveCopyBeforeClose(this),
                _ => false,
            };
        }
        finally { _confirmingPictureClose = false; }
    }

    private void ClosePicture(ImageWorkspace picture)
    {
        if (!_openPictures.Contains(picture) || !ConfirmPictureClose(picture)) return;
        int index = _openPictures.IndexOf(picture);
        if (index < 0) return;
        picture.PictureStateChanged -= RebuildPictureTabs;
        _openPictures.RemoveAt(index);
        if (ReferenceEquals(_activePicture, picture))
            ShowPicture(_openPictures.Count > 0 ? _openPictures[Math.Min(index, _openPictures.Count - 1)] : null);
        else RebuildPictureTabs();
    }
}
