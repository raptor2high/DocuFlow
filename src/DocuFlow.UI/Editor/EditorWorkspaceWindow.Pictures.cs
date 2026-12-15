using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DocuFlow.UI.Editor;

public partial class EditorWorkspaceWindow
{
    private static readonly string[] PreviewExtensions =
        [".jpg", ".jpeg", ".jfif", ".png", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".heic", ".avif"];

    private readonly List<ImageWorkspace> _openPictures = [];
    private ImageWorkspace? _activePicture;
    private bool _isLoadingPicture;
    private bool _isClosed;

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
        BitmapSource image;
        int width;
        int height;
        try
        {
            (image, width, height) = path is null
                ? ReadSample()
                : await Task.Run(() =>
                {
                    using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    return ReadPreview(stream);
                });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      NotSupportedException or COMException or ArgumentException or
                                      FormatException or InvalidOperationException)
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
        var picture = new ImageWorkspace(name, image, width, height, path);
        _openPictures.Add(picture);
        ShowPicture(picture);
    }

    private static (BitmapSource Picture, int Width, int Height) ReadSample()
    {
        var uri = new Uri("pack://application:,,,/DocuFlow.UI;component/Assets/editor-sample-bicycle.jpg");
        using var stream = Application.GetResourceStream(uri)?.Stream ?? throw new FileNotFoundException("Editor sample photo.");
        return ReadPreview(stream);
    }

    private static (BitmapSource Picture, int Width, int Height) ReadPreview(Stream stream)
    {
        const int maxPreviewEdge = 1800;
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        int width = frame.PixelWidth;
        int height = frame.PixelHeight;
        stream.Position = 0;

        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height && width > maxPreviewEdge) image.DecodePixelWidth = maxPreviewEdge;
        if (height > width && height > maxPreviewEdge) image.DecodePixelHeight = maxPreviewEdge;
        image.EndInit();
        image.Freeze();
        return (image, width, height);
    }

    private void ShowPicture(ImageWorkspace? picture)
    {
        if (_startupAnimation is not null) FinishStartup();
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
                Content = new TextBlock { Text = picture.DocumentName, TextTrimming = TextTrimming.CharacterEllipsis },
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

    private void ClosePicture(ImageWorkspace picture)
    {
        int index = _openPictures.IndexOf(picture);
        if (index < 0) return;
        _openPictures.RemoveAt(index);
        if (ReferenceEquals(_activePicture, picture))
            ShowPicture(_openPictures.Count > 0 ? _openPictures[Math.Min(index, _openPictures.Count - 1)] : null);
        else RebuildPictureTabs();
    }
}
