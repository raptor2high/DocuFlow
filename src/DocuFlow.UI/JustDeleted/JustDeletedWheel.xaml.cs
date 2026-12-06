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

namespace DocuFlow.UI.JustDeleted;

public partial class JustDeletedWheel : Window
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<RecycledItem>>> _load;
    private readonly Func<RecycledItem, CancellationToken, Task<RecycleRestore>> _restore;
    private readonly Func<bool> _openBin;
    private readonly CancellationTokenSource _lifetime = new();
    private Brush _segmentFill = Brushes.Transparent;
    private bool _busy, _restoring, _closed, _closing, _keyboardNavigation;

    public JustDeletedWheel(Func<CancellationToken, Task<IReadOnlyList<RecycledItem>>> load,
        Func<RecycledItem, CancellationToken, Task<RecycleRestore>> restore, Func<bool> openBin,
        WheelSize size = WheelSize.Standard)
    {
        _load = load;
        _restore = restore;
        _openBin = openBin;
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
        Deactivated += (_, _) => { if (!_restoring) Dismiss(); };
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
        if (_busy || count == 0 || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        int index = Keyboard.FocusedElement is Button tile ? Tiles.Children.IndexOf(tile) : -1;
        int next = e.Key switch
        {
            Key.Home => 0, Key.End => count - 1,
            Key.Left or Key.Up => index <= 0 ? count - 1 : index - 1,
            _ => (index + 1) % count,
        };
        _keyboardNavigation = true;
        ((Button)Tiles.Children[next]).Focus();
        UpdateHub();
        e.Handled = true;
    }

    private async Task RefreshAsync(string? message = null)
    {
        if (_closed || _busy) return;
        string? focusedId = ((Keyboard.FocusedElement as Button)?.DataContext as RecycledItem)?.Id;
        SetBusy(true);
        Tiles.Children.Clear();
        Empty.Visibility = Visibility.Visible;
        EmptyTitle.Text = "Checking the Recycle Bin…";
        EmptyDetail.Text = "";
        RefreshButton.Visibility = Visibility.Collapsed;
        Announce("");
        try
        {
            var items = await _load(_lifetime.Token);
            if (_closed) return;
            int count = Math.Min(items.Count, 8);
            for (int i = 0; i < count; i++) Tiles.Children.Add(MakeTile(items[i], i, count));
            Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyTitle.Text = "Nothing to restore";
            EmptyDetail.Text = "Items in the Recycle Bin appear here.";
            RefreshButton.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateHub();
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception ex) when (ex is COMException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (_closed) return;
            EmptyTitle.Text = "The Recycle Bin is unavailable";
            EmptyDetail.Text = "Refresh to try again.";
            RefreshButton.Visibility = Visibility.Visible;
        }
        finally { SetBusy(false); }
        if (_closed) return;
        if (message is not null) Announce(message);
        if (IsActive && _keyboardNavigation)
        {
            var restored = Tiles.Children.OfType<Button>().FirstOrDefault(tile => (tile.DataContext as RecycledItem)?.Id == focusedId);
            (restored ?? Tiles.Children.OfType<Button>().FirstOrDefault() ?? RefreshButton).Focus();
        }
    }

    private Button MakeTile(RecycledItem item, int index, int count)
    {
        double middle = WheelGeometry.MidAngle(index, count);
        double half = WheelGeometry.Step(count) / 2;
        double radians = middle * Math.PI / 180;
        var tile = new Button
        {
            Width = WheelGeometry.Extent, Height = WheelGeometry.Extent, TabIndex = index,
            Style = (Style)FindResource("DeletedItemSlice"), Background = _segmentFill,
            Tag = RadialWheel.Sector(middle - half, middle + half, WheelGeometry.Gap), DataContext = item,
            ToolTip = $"Restore {item.Name}\n{item.OriginalFolder}\nDeleted {item.DeletedAt.ToLocalTime():g}",
        };
        var icon = new TextBlock
        {
            Text = item.IsFolder ? "\uE8B7" : "\uE8A5", FontSize = 19, Height = 24, TextAlignment = TextAlignment.Center,
            Style = (Style)FindResource("Orbit.Glyph"),
        };
        var title = StringInfo.ParseCombiningCharacters(item.Name);
        int limit = count > 5 ? 15 : 22;
        var label = new TextBlock
        {
            Text = title.Length > limit ? item.Name[..title[limit - 1]] + "…" : item.Name,
            FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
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
        AutomationProperties.SetName(tile, $"Restore {item.Name}");
        AutomationProperties.SetHelpText(tile, $"Original folder {item.OriginalFolder}. Deleted {item.DeletedAt.ToLocalTime():g}.");
        tile.MouseEnter += (_, _) => UpdateHub();
        tile.MouseLeave += (_, _) => UpdateHub();
        tile.GotKeyboardFocus += (_, _) => UpdateHub();
        tile.LostKeyboardFocus += (_, _) => UpdateHub();
        tile.Click += async (_, _) => await RestoreAsync(item);
        if (!item.IsFolder) _ = LoadArtworkAsync(stack, item.Id);
        return tile;
    }

    private async Task LoadArtworkAsync(StackPanel stack, string path)
    {
        try
        {
            var picture = await Task.Run(() => ReadArtwork(path), _lifetime.Token);
            if (_closed || picture is null) return;
            stack.Children.RemoveAt(0);
            stack.Children.Insert(0, new Image { Width = 26, Height = 24, Source = picture });
        }
        catch (Exception ex) when (ex is OperationCanceledException or ExternalException or ArgumentException or
            IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    private static BitmapSource? ReadArtwork(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) return null;
        if (file.Extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" && file.Length <= 12 * 1024 * 1024)
        {
            try
            {
                using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var preview = new BitmapImage();
                preview.BeginInit();
                preview.CacheOption = BitmapCacheOption.OnLoad;
                preview.DecodePixelWidth = 56;
                preview.StreamSource = stream;
                preview.EndInit();
                preview.Freeze();
                return preview;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or ExternalException or ArgumentException) { }
        }
        return PeekIcons.Get(path, false);
    }

    private void UpdateHub()
    {
        var selected = Tiles.Children.OfType<Button>().FirstOrDefault(tile =>
            _keyboardNavigation ? tile.IsKeyboardFocused : tile.IsMouseOver);
        var item = selected?.DataContext as RecycledItem;
        Heading.Text = item?.Name ?? "Just deleted";
        if (item is null)
        {
            Hint.Text = Hub.IsMouseOver ? "Click to close" : "Click to restore";
            return;
        }
        var time = item.DeletedAt.Kind == DateTimeKind.Utc ? item.DeletedAt.ToLocalTime() : item.DeletedAt;
        var elapsed = DateTime.Now - time;
        string age = elapsed.TotalMinutes < 1 ? "Just now" : elapsed.TotalHours < 1 ? $"{(int)elapsed.TotalMinutes} min ago" :
            elapsed.TotalDays < 1 ? $"{(int)elapsed.TotalHours} h ago" : time.ToString("MMM d");
        string folder = Path.GetFileName(item.OriginalFolder);
        Hint.Text = folder.Length == 0 ? age : $"{age} · {folder}";
    }

    private async Task RestoreAsync(RecycledItem item)
    {
        if (_closed || _busy) return;
        _restoring = true;
        Topmost = false;
        SetBusy(true);
        Announce("Restoring the selected item…");
        RecycleRestore result;
        try { result = await _restore(item, _lifetime.Token); }
        catch (OperationCanceledException) when (_closed) { return; }
        finally
        {
            _restoring = false;
            if (!_closed) Topmost = true;
            SetBusy(false);
        }
        if (_closed) return;
        switch (result)
        {
            case RecycleRestore.Restored: Dismiss(); break;
            case RecycleRestore.Missing: await RefreshAsync("That item is no longer in the Recycle Bin."); break;
            case RecycleRestore.NameConflict: Announce("That name is already in use. Move or rename the existing item and try again."); break;
            default: Announce("Windows couldn’t confirm the restore. Open the Recycle Bin to check the item."); break;
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (_closed) return;
        Tiles.IsEnabled = RefreshButton.IsEnabled = OpenBinButton.IsEnabled = BinLink.IsEnabled = !busy;
    }

    private void Announce(string text)
    {
        Status.Text = text;
        Status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await RefreshAsync();
    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();
    private void OnOpenBin(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_openBin()) Dismiss();
        else Announce("Windows couldn’t open the Recycle Bin.");
    }
}
