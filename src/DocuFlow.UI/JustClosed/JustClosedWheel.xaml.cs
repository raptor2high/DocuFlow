using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using DocuFlow.UI.Common;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.JustClosed;

public enum ClosedHistoryState { Off, Unavailable, Ready }

public partial class JustClosedWheel : Window
{
    private static readonly int[] Positions = [1, 2, 5, 8, 7, 6, 3, 0];
    private readonly Func<ClosedHistoryState> _state;
    private readonly Func<IReadOnlyList<ClosedTarget>> _items;
    private readonly Func<ClosedTarget, Task<ClosedTargetResult>> _open;
    private readonly Action _enable;
    private readonly Action _clear;
    private readonly List<Button> _buttons = [];
    private bool _busy, _closed, _closing;

    public JustClosedWheel(Func<ClosedHistoryState> state, Func<IReadOnlyList<ClosedTarget>> items,
        Func<ClosedTarget, Task<ClosedTargetResult>> open, Action enable, Action clear)
    {
        _state = state;
        _items = items;
        _open = open;
        _enable = enable;
        _clear = clear;
        InitializeComponent();
        Deactivated += (_, _) => { if (!_busy) Dismiss(); };
        Closed += (_, _) => _closed = true;
    }

    public void ShowAt(Win32.POINT anchor)
    {
        Render();
        PointerPopup.Show(this, anchor);
        FocusAnAction();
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

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); return; }
        if (Keyboard.FocusedElement is not Button button || !_buttons.Contains(button)) return;
        if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        int index = _buttons.IndexOf(button), count = _buttons.Count;
        int next = e.Key switch
        {
            Key.Home => 0, Key.End => count - 1,
            Key.Left or Key.Up => (index + count - 1) % count,
            _ => (index + 1) % count,
        };
        _buttons[next].Focus();
        e.Handled = true;
    }

    private void Render(string? message = null)
    {
        ClosedHistoryState state = _state();
        var items = state == ClosedHistoryState.Ready ? _items() : [];
        _buttons.Clear();
        Tiles.Children.Clear();
        int count = Math.Min(items.Count, Positions.Length);
        var slots = new Button?[9];
        for (int index = 0; index < count; index++)
        {
            var item = items[index];
            var tile = MakeTile(item, index + 1);
            slots[Positions[(index * Positions.Length + count / 2) / count]] = tile;
            _buttons.Add(tile);
        }
        foreach (var slot in slots) Tiles.Children.Add((UIElement?)slot ?? new Border());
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
        Announce(message ?? (count == 0 ? "" : "Choose an item to reopen it."));
    }

    private Button MakeTile(ClosedTarget item, int order)
    {
        string glyph = item.Kind switch
        {
            ClosedTargetKind.Folder => "\uE8B7", ClosedTargetKind.Document => "\uE8A5", _ => "\uE7F4",
        };
        var labels = new StackPanel();
        labels.Children.Add(new TextBlock { Text = glyph, Style = (Style)FindResource("Orbit.Glyph"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left });
        labels.Children.Add(new TextBlock { Text = item.Name, Style = (Style)FindResource("Orbit.Text.BodyStrong"), FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        labels.Children.Add(new TextBlock { Text = item.Kind is ClosedTargetKind.App or ClosedTargetKind.PackagedApp ? "App" : item.Detail,
            Style = (Style)FindResource("Orbit.Text.Caption"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
        var tile = new Button { Content = labels, Tag = item, TabIndex = order, Style = (Style)FindResource("Orbit.Button.Standard"),
            Margin = new Thickness(3), Padding = new Thickness(7, 4, 7, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = $"Reopen {item.Name}\n{item.Detail}" };
        AutomationProperties.SetName(tile, $"Reopen {item.Name}");
        AutomationProperties.SetHelpText(tile, item.Detail);
        tile.Click += async (_, _) => await ReopenAsync(item);
        return tile;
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
            FocusAnAction();
        }
    }

    private void FocusAnAction()
    {
        (_buttons.FirstOrDefault() ?? (EnableHistory.IsVisible ? EnableHistory : CloseButton)).Focus();
    }

    private void Announce(string text)
    {
        Status.Text = text;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnEnable(object sender, RoutedEventArgs e) { _enable(); Render(); FocusAnAction(); }
    private void OnClear(object sender, RoutedEventArgs e) { _clear(); Render("Just closed history cleared."); FocusAnAction(); }
    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();
}
