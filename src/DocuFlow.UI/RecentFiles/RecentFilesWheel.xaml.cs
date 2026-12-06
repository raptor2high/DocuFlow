using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Peek;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.RecentFiles;

public enum RecentFileOpen { Opened, Revealed, Missing, Failed }

public partial class RecentFilesWheel : Window
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<RecentFile>>> _load;
    private readonly Func<RecentFile, CancellationToken, Task<RecentFileOpen>> _open;
    private readonly CancellationTokenSource _lifetime = new();
    private Brush _segmentFill = Brushes.Transparent;
    private bool _closing, _closed, _dragging, _busy, _keyboardNavigation;
    private Point _pressAt;
    private Button? _pressed;

    public RecentFilesWheel(Func<CancellationToken, Task<IReadOnlyList<RecentFile>>> load,
        Func<RecentFile, CancellationToken, Task<RecentFileOpen>> open, WheelSize size = WheelSize.Standard)
    {
        _load = load;
        _open = open;
        InitializeComponent();
        Face.Width = Face.Height = WheelGeometry.Extent;
        Disc.Width = Disc.Height = Rim.Width = Rim.Height = Backdrop.Width = Backdrop.Height = WheelGeometry.Disc;
        Backdrop.Clip = new EllipseGeometry(new Point(WheelGeometry.DiscR, WheelGeometry.DiscR),
            WheelGeometry.DiscR, WheelGeometry.DiscR);
        Scale.Width = Scale.Height = WheelGeometry.Extent * WheelGeometry.SizeFactor(size);
        ApplyMaterial();
        ThemeManager.Current.Changed += ApplyMaterial;
        Face.MouseMove += (_, _) => { _keyboardNavigation = false; UpdateHub(); };
        Face.MouseLeave += (_, _) => UpdateHub();
        Loaded += async (_, _) => await RefreshAsync();
        Deactivated += (_, _) => { if (!_dragging) Dismiss(); };
        Closed += (_, _) =>
        {
            _closed = true;
            ThemeManager.Current.Changed -= ApplyMaterial;
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    public void ShowAt(Win32.POINT anchor)
    {
        PointerPopup.Show(this, anchor, () =>
        {
            if (ThemeManager.Current.GlassEnabled)
            {
                var topLeft = Backdrop.PointToScreen(new Point());
                var bottomRight = Backdrop.PointToScreen(new Point(Backdrop.ActualWidth, Backdrop.ActualHeight));
                Glass.Source = ScreenInfo.Capture(new Win32.RECT((int)topLeft.X, (int)topLeft.Y, (int)bottomRight.X, (int)bottomRight.Y));
            }
            WheelOpeningAnimation.Play(Face, OpeningScale);
        });
        if (!IsKeyboardFocusWithin) Focus();
    }

    private void ApplyMaterial()
    {
        bool highContrast = ThemeManager.Current.HighContrast;
        Disc.Fill = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelBase"));
        Hub.Fill = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelHub"));
        _segmentFill = highContrast ? SystemColors.ControlBrush : new SolidColorBrush(ThemeManager.Token("WheelSegment"))
            { Opacity = ThemeManager.Current.GlassEnabled ? 0.9 : 1 };
        foreach (Button button in Tiles.Children) button.Background = _segmentFill;
        if (!ThemeManager.Current.GlassEnabled) Glass.Source = null;
    }

    public void Dismiss()
    {
        if (!_closed && !_closing) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
        _closing = !e.Cancel;
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        _keyboardNavigation = false;
        if (e.ChangedButton == MouseButton.Right) { e.Handled = true; Dismiss(); }
    }

    protected override async void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); return; }
        if (e.Key == Key.F5) { e.Handled = true; if (!e.IsRepeat) await RefreshAsync(); return; }
        if (e.Key == Key.Tab) { _keyboardNavigation = true; return; }
        if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
        int count = Tiles.Children.Count;
        if (count == 0 || _busy || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        int current = Keyboard.FocusedElement is Button button ? Tiles.Children.IndexOf(button) : -1;
        int next = e.Key switch
        {
            Key.Home => 0,
            Key.End => count - 1,
            Key.Up or Key.Left => current <= 0 ? count - 1 : current - 1,
            _ => (current + 1) % count,
        };
        _keyboardNavigation = true;
        ((Button)Tiles.Children[next]).Focus();
        UpdateHub();
        e.Handled = true;
    }

    private async Task RefreshAsync(string? notice = null)
    {
        if (_closed || _busy || _dragging) return;
        _busy = true;
        string? focusedPath = ((Keyboard.FocusedElement as Button)?.DataContext as RecentFile)?.Path;
        Tiles.Children.Clear();
        Empty.Visibility = Visibility.Visible;
        EmptyTitle.Text = "Finding recent files…";
        EmptyDetail.Text = "";
        EmptyRefresh.Visibility = Visibility.Collapsed;
        Status.Visibility = Visibility.Collapsed;
        try
        {
            var files = await _load(_lifetime.Token);
            if (_closed) return;
            Render(files);
            if (notice is not null) Announce(notice);
            if (IsActive && _keyboardNavigation)
            {
                var restored = Tiles.Children.OfType<Button>().FirstOrDefault(tile =>
                    tile.DataContext is RecentFile file && string.Equals(file.Path, focusedPath, StringComparison.OrdinalIgnoreCase));
                (restored ?? Tiles.Children.OfType<Button>().FirstOrDefault() ?? EmptyRefresh).Focus();
            }
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or COMException)
        {
            if (_closed) return;
            EmptyTitle.Text = "Recent files are unavailable";
            EmptyDetail.Text = "Refresh to try again.";
            EmptyRefresh.Visibility = Visibility.Visible;
        }
        finally { _busy = false; }
    }

    private void Render(IReadOnlyList<RecentFile> files)
    {
        int count = Math.Min(files.Count, 8);
        for (int i = 0; i < count; i++) Tiles.Children.Add(MakeTile(files[i], i, count));
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = "No recent files";
        EmptyDetail.Text = "Save or open a file, or download one to Downloads.";
        EmptyRefresh.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateHub();
        UIElementAutomationPeer.CreatePeerForElement(EmptyTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private Button MakeTile(RecentFile file, int index, int count)
    {
        double middle = WheelGeometry.MidAngle(index, count);
        double radians = middle * Math.PI / 180;
        double half = WheelGeometry.Step(count) / 2;
        string action = file.OpenInExplorer ? "Show in File Explorer" : "Open";
        var tile = new Button
        {
            Width = WheelGeometry.Extent, Height = WheelGeometry.Extent, TabIndex = index,
            Style = (Style)FindResource("RecentFileSlice"), Background = _segmentFill,
            Tag = RadialWheel.Sector(middle - half, middle + half, WheelGeometry.Gap), DataContext = file,
            ToolTip = $"{action} {file.Name}\n{file.Path}",
        };
        var icon = new TextBlock
        {
            Text = "\uE8A5", FontSize = 19, Height = 24, TextAlignment = TextAlignment.Center,
            Style = (Style)FindResource("Orbit.Glyph"),
        };
        var label = new TextBlock
        {
            Text = ShortName(file.Name, count), FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 28,
            Margin = new Thickness(0, 2, 0, 0),
        };
        foreach (var block in new[] { icon, label })
            block.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Control.Foreground)) { Source = tile });
        var stack = new StackPanel { Width = count > 5 ? 55 : 76, Children = { icon, label } };
        stack.Measure(new Size(stack.Width, double.PositiveInfinity));
        var content = new Canvas();
        const double center = WheelGeometry.Extent / 2;
        Canvas.SetLeft(stack, center + WheelGeometry.LabelR * Math.Cos(radians) - stack.Width / 2);
        Canvas.SetTop(stack, center + WheelGeometry.LabelR * Math.Sin(radians) - stack.DesiredSize.Height / 2);
        content.Children.Add(stack);
        tile.Content = content;
        AutomationProperties.SetName(tile, $"{action} {file.Name}");
        AutomationProperties.SetHelpText(tile, $"{FileDetails(file)}. Drag to copy the file.");
        tile.MouseEnter += (_, _) => UpdateHub();
        tile.MouseLeave += (_, _) => UpdateHub();
        tile.GotKeyboardFocus += (_, _) => UpdateHub();
        tile.LostKeyboardFocus += (_, _) => UpdateHub();
        tile.Click += async (_, _) => await OpenAsync(file);
        tile.PreviewMouseLeftButtonDown += (_, e) => { _pressed = tile; _pressAt = e.GetPosition(this); };
        tile.PreviewMouseLeftButtonUp += (_, _) => _pressed = null;
        tile.PreviewMouseMove += (_, e) => StartDrag(tile, file, e);
        _ = LoadArtworkAsync(stack, file.Path);
        return tile;
    }

    private static string ShortName(string title, int count)
    {
        int limit = count > 5 ? 15 : 22;
        var elements = StringInfo.ParseCombiningCharacters(title);
        return elements.Length > limit ? title[..elements[limit - 1]] + "…" : title;
    }

    private async Task LoadArtworkAsync(StackPanel stack, string path)
    {
        try
        {
            var artwork = await Task.Run(() => ReadArtwork(path), _lifetime.Token);
            if (_closed || artwork is null) return;
            stack.Children.RemoveAt(0);
            stack.Children.Insert(0, new Image { Width = 26, Height = 24, Source = artwork });
        }
        catch (Exception ex) when (ex is OperationCanceledException or ExternalException or ArgumentException or
            IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    private static BitmapSource? ReadArtwork(string path)
    {
        if (!RecentFileCatalog.IsAvailable(path)) return null;
        if (Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" &&
            new FileInfo(path).Length <= 12 * 1024 * 1024)
        {
            try
            {
                using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var frame = new BitmapImage();
                frame.BeginInit();
                frame.CacheOption = BitmapCacheOption.OnLoad;
                frame.DecodePixelWidth = 56;
                frame.StreamSource = stream;
                frame.EndInit();
                frame.Freeze();
                return frame;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or ExternalException or ArgumentException) { }
        }
        return PeekIcons.Get(path, false);
    }

    private static string FileDetails(RecentFile file)
    {
        if (file.OpenInExplorer) return "Show in Explorer";
        var elapsed = DateTime.UtcNow - file.ActivityUtc;
        string age = elapsed.TotalMinutes < 1 ? "Just now" : elapsed.TotalHours < 1 ? $"{(int)elapsed.TotalMinutes} min ago" :
            elapsed.TotalDays < 1 ? $"{(int)elapsed.TotalHours} h ago" : file.ActivityUtc.ToLocalTime().ToString("MMM d");
        string? folder = Path.GetFileName(Path.GetDirectoryName(file.Path));
        return string.IsNullOrEmpty(folder) ? age : $"{folder} · {age}";
    }

    private void UpdateHub()
    {
        var selected = Tiles.Children.OfType<Button>().FirstOrDefault(button =>
            _keyboardNavigation ? button.IsKeyboardFocused : button.IsMouseOver);
        var file = selected?.DataContext as RecentFile;
        Heading.Text = file?.Name ?? "Recent";
        Hint.Text = file is null ? (Hub.IsMouseOver ? "Click to close" : "Choose a file") : FileDetails(file);
    }

    private async Task OpenAsync(RecentFile file)
    {
        if (_closed || _busy || _dragging) return;
        _busy = true;
        Announce(file.OpenInExplorer ? "Opening File Explorer…" : "Opening the file…");
        RecentFileOpen result;
        try { result = await _open(file, _lifetime.Token); }
        catch (OperationCanceledException) when (_closed) { return; }
        finally { _busy = false; }
        if (_closed) return;
        if (result is RecentFileOpen.Opened or RecentFileOpen.Revealed) Dismiss();
        else if (result == RecentFileOpen.Missing) await RefreshAsync("That file is no longer available.");
        else Announce("Windows couldn’t open this file. You can still drag it to copy it.");
    }

    private async void StartDrag(Button tile, RecentFile file, MouseEventArgs e)
    {
        if (_closed || _busy || _dragging || e.LeftButton != MouseButtonState.Pressed || _pressed != tile) return;
        var delta = e.GetPosition(this) - _pressAt;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        e.Handled = true;
        _pressed = null;
        tile.ReleaseMouseCapture();
        if (!RecentFileCatalog.IsAvailable(file.Path)) { await RefreshAsync("That file is no longer available."); return; }

        _dragging = true;
        Opacity = 0;
        DragDropEffects result = DragDropEffects.None;
        try { result = DragDrop.DoDragDrop(tile, new DataObject(DataFormats.FileDrop, new[] { file.Path }), DragDropEffects.Copy); }
        catch (Exception ex) when (ex is InvalidOperationException or COMException) { Announce("Windows couldn’t start the drag. Try again."); }
        finally { _dragging = false; }
        if (_closed) return;
        if (result != DragDropEffects.None || !IsActive) Dismiss();
        else { Opacity = 1; tile.Focus(); }
    }

    private void Announce(string message)
    {
        Status.Text = message;
        Status.Visibility = Visibility.Visible;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await RefreshAsync();
    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();
}
