using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using DocuFlow.UI.Common;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.ClipboardWheel;

public partial class ClipboardWheelWindow : Window
{
    // Newest at twelve o’clock, then clockwise. Leave the middle for history controls.
    private static readonly int[] Positions = [1, 2, 5, 8, 7, 6, 3, 0];
    private readonly ClipboardWheelHistory _history;
    private readonly Func<bool> _enabled;
    private readonly Action _enable, _copied;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _closing, _closed, _busy;

    public ClipboardWheelWindow(ClipboardWheelHistory history, Func<bool> enabled, Action enable, Action copied)
    {
        _history = history;
        _enabled = enabled;
        _enable = enable;
        _copied = copied;
        InitializeComponent();
        Render();
        _history.Changed += Render;
        Deactivated += (_, _) => Dismiss();
        Closed += (_, _) =>
        {
            _closed = true;
            _history.Changed -= Render;
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    public void ShowAt(Win32.POINT anchor)
    {
        PointerPopup.Show(this, anchor);
        FocusFirst();
    }

    private void FocusFirst() => (Tiles.Children[Positions[0]] is Button button && button.IsEnabled ? button
        : EnableButton.IsVisible ? EnableButton : CloseButton).Focus();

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

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); return; }
        if (Keyboard.FocusedElement is not Button button || button.Tag is not ClipboardHistoryEntry || _busy) return;
        if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
        int current = Array.IndexOf(Positions, Tiles.Children.IndexOf(button));
        if (current < 0 || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        int count = _history.Items.Count;
        int next = e.Key switch
        {
            Key.Home => 0, Key.End => count - 1,
            Key.Up or Key.Left => (current + count - 1) % count,
            _ => (current + 1) % count,
        };
        ((Button)Tiles.Children[Positions[next]]).Focus();
        e.Handled = true;
    }

    private void Render()
    {
        bool entriesFocused = Tiles.IsKeyboardFocusWithin;
        var previous = (Keyboard.FocusedElement as Button)?.Tag as ClipboardHistoryEntry;
        Tiles.Children.Clear();
        int count = _history.Items.Count;
        for (int position = 0; position < 9; position++)
        {
            int index = Array.IndexOf(Positions, position);
            if (index >= 0 && index < count) Tiles.Children.Add(MakeTile(_history.Items[index], index + 1));
            else Tiles.Children.Add(position == 4 && count > 0 ? MakeCenter(count) : new Border());
        }
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool enabled = _enabled();
        EmptyTitle.Text = !enabled ? "Clipboard history is off" : !_history.IsListening ? "Clipboard history is unavailable" : "Nothing copied yet";
        EmptyDetail.Text = !enabled ? "Keep up to eight recent copies in memory until you quit."
            : !_history.IsListening ? "Close and reopen the wheel to try again."
            : "Copy text, an image, or files to see them here.";
        EnableButton.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        Status.Visibility = count == 0 && Status.Text == "Choose an item, then paste with Ctrl + V." ? Visibility.Hidden : Visibility.Visible;
        if (entriesFocused && !_busy)
        {
            var same = Tiles.Children.OfType<Button>().FirstOrDefault(button => ReferenceEquals(button.Tag, previous));
            if (same is null) FocusFirst();
            else same.Focus();
        }
    }

    private Button MakeTile(ClipboardHistoryEntry entry, int order)
    {
        string glyph = entry.Kind switch { ClipboardItemKind.Text => "\uE8D2", ClipboardItemKind.Image => "\uEB9F", _ => "\uE8B7" };
        var tile = new Button
        {
            Tag = entry, Style = (Style)FindResource("Orbit.Button.Standard"), Margin = new Thickness(3),
            Padding = new Thickness(7, 4, 7, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsEnabled = !_busy, TabIndex = order, ToolTip = entry.Title,
        };
        var labels = new StackPanel();
        labels.Children.Add(new TextBlock { Text = glyph, Style = (Style)FindResource("Orbit.Glyph"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left });
        labels.Children.Add(new TextBlock { Text = entry.Title, Style = (Style)FindResource("Orbit.Text.BodyStrong"), FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        labels.Children.Add(new TextBlock { Text = entry.Detail, Style = (Style)FindResource("Orbit.Text.Caption"), FontSize = 11 });
        tile.Content = labels;
        AutomationProperties.SetName(tile, $"{entry.Detail}, {entry.Title}");
        AutomationProperties.SetHelpText(tile, "Put this item on the clipboard.");
        tile.Click += async (_, _) => await UseAsync(entry);
        return tile;
    }

    private StackPanel MakeCenter(int count)
    {
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(new TextBlock { Text = $"{count} / 8", Style = (Style)FindResource("Orbit.Text.Caption"), TextAlignment = TextAlignment.Center });
        var clear = new Button
        {
            Content = "Clear history", Style = (Style)FindResource("Orbit.Button.Link"), HorizontalAlignment = HorizontalAlignment.Center,
            ToolTip = "Remove DocuFlow’s saved items and keep the current Windows clipboard.", IsEnabled = !_busy, TabIndex = 9,
        };
        clear.Click += (_, _) => { _history.Clear(); ShowStatus("DocuFlow history cleared."); FocusFirst(); };
        center.Children.Add(clear);
        return center;
    }

    private async Task UseAsync(ClipboardHistoryEntry item)
    {
        if (_busy || _closed) return;
        _busy = true;
        Render();
        ShowStatus("Restoring the selected copy…");
        var result = await _history.UseAsync(item, _lifetime.Token);
        _busy = false;
        if (_closed) return;
        if (result == ClipboardRestore.Restored)
        {
            Dismiss();
            _copied();
            return;
        }
        Render();
        FocusFirst();
        ShowStatus(result switch
        {
            ClipboardRestore.Changed => "The clipboard changed. Select the item again to restore it.",
            ClipboardRestore.MissingFiles => "A file or folder moved or was removed. The copy was removed from history.",
            ClipboardRestore.Cancelled => "The copy was cancelled. Select the item again to retry.",
            _ => "Windows couldn’t set the clipboard. Select the item again to retry.",
        });
    }

    private void OnEnable(object sender, RoutedEventArgs e)
    {
        _enable();
        Render();
        FocusFirst();
    }

    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();

    private void ShowStatus(string text)
    {
        Status.Visibility = Visibility.Visible;
        Status.Text = text;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
