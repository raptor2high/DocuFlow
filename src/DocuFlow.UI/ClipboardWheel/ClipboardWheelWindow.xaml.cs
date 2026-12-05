using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Peek;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.ClipboardWheel;

public partial class ClipboardWheelWindow : Window
{
    private readonly ClipboardWheelHistory _history;
    private readonly ClipboardPasteTarget? _target;
    private readonly Func<bool> _allowPaste, _enabled;
    private readonly Action _enable, _copied;
    private readonly CancellationTokenSource _lifetime = new();
    private Brush _segmentFill = Brushes.Transparent;
    private bool _closing, _closed, _busy, _handingOff, _keyboardNavigation;

    public ClipboardWheelWindow(ClipboardWheelHistory history, WheelSize size, ClipboardPasteTarget? target,
        Func<bool> allowPaste, Func<bool> enabled, Action enable, Action copied)
    {
        _history = history;
        _target = target;
        _allowPaste = allowPaste;
        _enabled = enabled;
        _enable = enable;
        _copied = copied;
        InitializeComponent();
        Face.Width = Face.Height = WheelGeometry.Extent;
        Disc.Width = Disc.Height = Rim.Width = Rim.Height = Backdrop.Width = Backdrop.Height = WheelGeometry.Disc;
        Backdrop.Clip = new EllipseGeometry(new Point(WheelGeometry.DiscR, WheelGeometry.DiscR),
            WheelGeometry.DiscR, WheelGeometry.DiscR);
        Scale.Width = Scale.Height = WheelGeometry.Extent * WheelGeometry.SizeFactor(size);
        ApplyMaterial();
        Render();
        _history.Changed += Render;
        ThemeManager.Current.Changed += ApplyMaterial;
        Face.MouseMove += (_, _) => { _keyboardNavigation = false; UpdateHub(); };
        Face.MouseLeave += (_, _) => UpdateHub();
        Deactivated += (_, _) => { if (!_handingOff) Dismiss(); };
        Closed += (_, _) =>
        {
            _closed = true;
            _history.Changed -= Render;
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

    private void FocusEmpty() => (EnableButton.IsVisible ? EnableButton : CloseButton).Focus();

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

    private void Render()
    {
        bool hadItemFocus = Tiles.IsKeyboardFocusWithin;
        var selected = (Keyboard.FocusedElement as Button)?.DataContext as ClipboardHistoryEntry;
        Tiles.Children.Clear();
        int count = _history.Items.Count;
        for (int i = 0; i < count; i++)
            Tiles.Children.Add(MakeTile(_history.Items[i], i, count));

        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool enabled = _enabled();
        EmptyTitle.Text = !enabled ? "Clipboard history is off" : !_history.IsListening ? "Clipboard history is unavailable" : "Nothing copied yet";
        EmptyDetail.Text = !enabled ? "Keep up to eight recent copies in memory until you quit."
            : !_history.IsListening ? "Close and reopen the wheel to try again."
            : "Copy text, an image, or files to see them here.";
        EnableButton.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        ClearButton.IsEnabled = !_busy;
        if (hadItemFocus && !_busy)
        {
            var item = Tiles.Children.OfType<Button>().FirstOrDefault(button => ReferenceEquals(button.DataContext, selected))
                ?? Tiles.Children.OfType<Button>().FirstOrDefault();
            if (item is null) FocusEmpty();
            else item.Focus();
        }
        UpdateHub();
    }

    private Button MakeTile(ClipboardHistoryEntry entry, int index, int count)
    {
        double middle = WheelGeometry.MidAngle(index, count);
        double radians = middle * Math.PI / 180;
        double half = WheelGeometry.Step(count) / 2;
        var tile = new Button
        {
            Width = WheelGeometry.Extent, Height = WheelGeometry.Extent, TabIndex = index,
            Style = (Style)FindResource("ClipboardSlice"), Background = _segmentFill,
            Tag = RadialWheel.Sector(middle - half, middle + half, WheelGeometry.Gap), DataContext = entry,
            IsEnabled = !_busy, ToolTip = entry.Title,
        };
        string glyph = entry.Kind switch { ClipboardItemKind.Text => "\uE8C8", ClipboardItemKind.Image => "\uEB9F", _ => "\uE8A5" };
        var icon = new TextBlock
        {
            Text = glyph, FontSize = 18, Height = 22, TextAlignment = TextAlignment.Center,
            Style = (Style)FindResource("Orbit.Glyph"),
        };
        var label = new TextBlock
        {
            Text = ShortTitle(entry.Title, count), FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 28,
            Margin = new Thickness(0, 2, 0, 0),
        };
        foreach (var block in new[] { icon, label })
            block.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Control.Foreground)) { Source = tile });
        var stack = new StackPanel { Width = count > 5 ? 56 : 78, Children = { icon, label } };
        stack.Measure(new Size(stack.Width, double.PositiveInfinity));
        var content = new Canvas();
        const double center = WheelGeometry.Extent / 2;
        Canvas.SetLeft(stack, center + WheelGeometry.LabelR * Math.Cos(radians) - stack.Width / 2);
        Canvas.SetTop(stack, center + WheelGeometry.LabelR * Math.Sin(radians) - stack.DesiredSize.Height / 2);
        content.Children.Add(stack);
        tile.Content = content;
        AutomationProperties.SetName(tile, $"{entry.Detail}, {entry.Title}");
        AutomationProperties.SetHelpText(tile, _target is null ? "Restore this item to the clipboard." : "Paste this item into the original window.");
        tile.MouseEnter += (_, _) => UpdateHub();
        tile.MouseLeave += (_, _) => UpdateHub();
        tile.GotKeyboardFocus += (_, _) => UpdateHub();
        tile.LostKeyboardFocus += (_, _) => UpdateHub();
        tile.Click += async (_, _) => await UseAsync(entry);
        if (entry.FirstPath is { } path) _ = LoadFileIconAsync(stack, path);
        return tile;
    }

    private static string ShortTitle(string title, int count)
    {
        int limit = count > 5 ? 15 : 23;
        var elements = StringInfo.ParseCombiningCharacters(title);
        return elements.Length > limit ? title[..elements[limit - 1]] + "…" : title;
    }

    private async Task LoadFileIconAsync(StackPanel stack, string path)
    {
        try
        {
            if (await Task.Run(() => PeekIcons.Get(path, false), _lifetime.Token) is { } source && !_closed)
            {
                stack.Children.RemoveAt(0);
                stack.Children.Insert(0, new Image { Width = 22, Height = 22, Source = source });
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or System.Runtime.InteropServices.ExternalException or ArgumentException) { }
    }

    private void UpdateHub()
    {
        var selected = Tiles.Children.OfType<Button>().FirstOrDefault(button =>
            _keyboardNavigation ? button.IsKeyboardFocused : button.IsMouseOver);
        var entry = selected?.DataContext as ClipboardHistoryEntry;
        Heading.Text = entry?.Title ?? "Clipboard";
        Hint.Text = entry is null ? (Hub.IsMouseOver ? "Click to close" : "Choose a copy") :
            _target is null ? $"{entry.Detail} · Restore copy" : $"{entry.Detail} · Click to paste";
    }

    private async Task UseAsync(ClipboardHistoryEntry item)
    {
        if (_busy || _closed) return;
        _busy = true;
        foreach (Button button in Tiles.Children) button.IsEnabled = false;
        ClearButton.IsEnabled = false;
        ShowStatus("Restoring the selected copy…");
        var token = _lifetime.Token;
        var (result, sequence) = await _history.UseAsync(item, token);
        if (_closed) return;
        if (result == ClipboardRestore.Restored)
        {
            _handingOff = true;
            bool pasted = _target is not null && await _target.TryPasteAsync(new WindowInteropHelper(this).Handle, sequence, token, _allowPaste);
            _handingOff = false;
            if (_closed) return;
            Dismiss();
            if (!pasted && ClipboardPasteTarget.IsCurrent(sequence)) _copied();
            return;
        }
        _busy = false;
        Render();
        if (Empty.Visibility == Visibility.Visible) FocusEmpty();
        else ((Button)Tiles.Children[0]).Focus();
        ShowStatus(result switch
        {
            ClipboardRestore.Changed => "The clipboard changed. Select the item again to restore it.",
            ClipboardRestore.MissingFiles => "A file or folder moved or was removed. The copy was removed from history.",
            ClipboardRestore.Cancelled => "The copy was cancelled. Select the item again to retry.",
            _ => "Windows couldn’t set the clipboard. Select the item again to retry.",
        });
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        ShowStatus("DocuFlow history cleared.");
        FocusEmpty();
    }

    private void OnEnable(object sender, RoutedEventArgs e)
    {
        _enable();
        Render();
        FocusEmpty();
    }

    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();

    private void ShowStatus(string text)
    {
        Status.Visibility = Visibility.Visible;
        Status.Text = text;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
