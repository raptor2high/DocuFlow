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
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Peek;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.JustClosed;

public enum ClosedHistoryState { Off, Unavailable, Ready }

public partial class JustClosedWheel : Window
{
    private readonly Func<ClosedHistoryState> _state;
    private readonly Func<IReadOnlyList<ClosedTarget>> _items;
    private readonly Func<ClosedTarget, Task<ClosedTargetResult>> _open;
    private readonly Action _enable, _clear;
    private readonly CancellationTokenSource _lifetime = new();
    private Brush _segmentFill = Brushes.Transparent;
    private bool _busy, _closed, _closing, _keyboardNavigation;

    public JustClosedWheel(Func<ClosedHistoryState> state, Func<IReadOnlyList<ClosedTarget>> items,
        Func<ClosedTarget, Task<ClosedTargetResult>> open, Action enable, Action clear, WheelSize size = WheelSize.Standard)
    {
        _state = state;
        _items = items;
        _open = open;
        _enable = enable;
        _clear = clear;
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
        Deactivated += (_, _) => { if (!_busy) Dismiss(); };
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
        Render();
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
        if (Empty.IsVisible) FocusEmpty();
        else Focus();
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

    private void FocusEmpty() => (EnableHistory.IsVisible ? EnableHistory : CloseButton).Focus();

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

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); return; }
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

    private void Render(string? message = null)
    {
        ClosedHistoryState state = _state();
        var items = state == ClosedHistoryState.Ready ? _items() : [];
        Tiles.Children.Clear();
        int count = Math.Min(items.Count, 8);
        for (int index = 0; index < count; index++) Tiles.Children.Add(MakeTile(items[index], index, count));

        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = state switch
        {
            ClosedHistoryState.Off => "Just closed history is off",
            ClosedHistoryState.Unavailable => "Windows history tracking is unavailable",
            _ => "Nothing closed yet",
        };
        EmptyDetail.Text = state switch
        {
            ClosedHistoryState.Off => "Turn it on to remember up to eight closures in this session.",
            ClosedHistoryState.Unavailable => "Try starting Just closed again.",
            _ => "Close a folder, a saved document, or an app window and it can appear here.",
        };
        EnableHistory.Visibility = state == ClosedHistoryState.Ready ? Visibility.Collapsed : Visibility.Visible;
        EnableHistory.Content = state == ClosedHistoryState.Off ? "Turn on history" : "Retry";
        ClearHistory.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateHub();
        Announce(message ?? "");
    }

    private Button MakeTile(ClosedTarget item, int index, int count)
    {
        double middle = WheelGeometry.MidAngle(index, count);
        double half = WheelGeometry.Step(count) / 2;
        double radians = middle * Math.PI / 180;
        var tile = new Button
        {
            Width = WheelGeometry.Extent, Height = WheelGeometry.Extent, TabIndex = index,
            Style = (Style)FindResource("ClosedItemSlice"), Background = _segmentFill,
            Tag = RadialWheel.Sector(middle - half, middle + half, WheelGeometry.Gap), DataContext = item,
            ToolTip = $"Reopen {item.Name}\n{item.Detail}",
        };
        string glyph = item.Kind switch
        {
            ClosedTargetKind.Folder => "\uE8B7", ClosedTargetKind.Document => "\uE8A5", _ => "\uE7F4",
        };
        var icon = new TextBlock
        {
            Text = glyph, FontSize = 22, Height = 28, TextAlignment = TextAlignment.Center,
            Style = (Style)FindResource("Orbit.Glyph"),
        };
        var title = StringInfo.ParseCombiningCharacters(item.Name);
        int limit = count > 5 ? 15 : 24;
        var label = new TextBlock
        {
            Text = title.Length > limit ? item.Name[..title[limit - 1]] + "…" : item.Name,
            FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 28,
            Margin = new Thickness(0, 2, 0, 0),
        };
        foreach (var block in new[] { icon, label })
            block.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Control.Foreground)) { Source = tile });
        var stack = new StackPanel { Width = count > 5 ? 55 : 84, Children = { icon, label } };
        stack.Measure(new Size(stack.Width, double.PositiveInfinity));
        var content = new Canvas();
        const double center = WheelGeometry.Extent / 2;
        Canvas.SetLeft(stack, center + WheelGeometry.LabelR * Math.Cos(radians) - stack.Width / 2);
        Canvas.SetTop(stack, center + WheelGeometry.LabelR * Math.Sin(radians) - stack.DesiredSize.Height / 2);
        content.Children.Add(stack);
        tile.Content = content;
        AutomationProperties.SetName(tile, $"Reopen {item.Name}");
        AutomationProperties.SetHelpText(tile, $"{item.Detail}. {ClosedWhen(item)}.");
        tile.MouseEnter += (_, _) => UpdateHub();
        tile.MouseLeave += (_, _) => UpdateHub();
        tile.GotKeyboardFocus += (_, _) => UpdateHub();
        tile.LostKeyboardFocus += (_, _) => UpdateHub();
        tile.Click += async (_, _) => await ReopenAsync(item);
        string? iconPath = item.IconPath ?? (item.Kind == ClosedTargetKind.PackagedApp ? null : item.Target);
        if (iconPath is not null) _ = LoadIconAsync(stack, iconPath);
        return tile;
    }

    private async Task LoadIconAsync(StackPanel stack, string path)
    {
        try
        {
            var picture = await Task.Run(() => PeekIcons.Get(path, false), _lifetime.Token);
            if (_closed || picture is null) return;
            stack.Children.RemoveAt(0);
            stack.Children.Insert(0, new Image { Width = 28, Height = 28, Source = picture });
        }
        catch (Exception ex) when (ex is OperationCanceledException or ExternalException or ArgumentException or
            IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    private static string ClosedWhen(ClosedTarget item)
    {
        if (item.ClosedAt is not { } time) return "Click to reopen";
        var elapsed = DateTimeOffset.UtcNow - time;
        return elapsed.TotalMinutes < 1 ? "Closed just now" : elapsed.TotalHours < 1 ? $"Closed {(int)elapsed.TotalMinutes} min ago" :
            elapsed.TotalDays < 1 ? $"Closed {(int)elapsed.TotalHours} h ago" : $"Closed {time.ToLocalTime():MMM d}";
    }

    private void UpdateHub()
    {
        var selected = Tiles.Children.OfType<Button>().FirstOrDefault(tile =>
            _keyboardNavigation ? tile.IsKeyboardFocused : tile.IsMouseOver);
        var item = selected?.DataContext as ClosedTarget;
        Heading.Text = item?.Name ?? "Just closed";
        Hint.Text = item is null ? Hub.IsMouseOver ? "Click to close" : "Click one to reopen" : ClosedWhen(item);
    }

    private async Task ReopenAsync(ClosedTarget item)
    {
        if (_busy || _closed) return;
        _busy = true;
        Tiles.IsEnabled = ClearHistory.IsEnabled = false;
        Announce("Opening…");
        ClosedTargetResult result;
        try { result = await _open(item); }
        finally
        {
            _busy = false;
            if (!_closed) Tiles.IsEnabled = ClearHistory.IsEnabled = true;
        }
        if (_closed) return;
        if (result == ClosedTargetResult.Opened) Dismiss();
        else
        {
            Render(result == ClosedTargetResult.Missing ? "That item is no longer available." : "Windows couldn’t reopen that item. Try again.");
            if (Empty.IsVisible) FocusEmpty();
            else if (_keyboardNavigation)
            {
                var items = Tiles.Children.OfType<Button>();
                (items.FirstOrDefault(tile => Equals(tile.DataContext, item)) ?? items.First()).Focus();
            }
        }
    }

    private void Announce(string text)
    {
        Status.Text = text;
        Status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnEnable(object sender, RoutedEventArgs e) { _enable(); Render(); if (Empty.IsVisible) FocusEmpty(); }
    private void OnClear(object sender, RoutedEventArgs e) { _clear(); Render("Just closed history cleared."); FocusEmpty(); }
    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();
}
