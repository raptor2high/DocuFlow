using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using DocuFlow.UI.Common;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.JustDeleted;

public partial class JustDeletedWheel : Window
{
    private static readonly int[] Positions = [1, 2, 5, 8, 7, 6, 3, 0];
    private const string ReadyText = "Select an item to restore it to its original folder.";
    private readonly Func<CancellationToken, Task<IReadOnlyList<RecycledItem>>> _load;
    private readonly Func<RecycledItem, CancellationToken, Task<RecycleRestore>> _restore;
    private readonly Func<bool> _openBin;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _busy, _restoring, _closed, _closing;

    public JustDeletedWheel(Func<CancellationToken, Task<IReadOnlyList<RecycledItem>>> load,
        Func<RecycledItem, CancellationToken, Task<RecycleRestore>> restore, Func<bool> openBin)
    {
        _load = load;
        _restore = restore;
        _openBin = openBin;
        InitializeComponent();
        Loaded += async (_, _) => await RefreshAsync();
        Deactivated += (_, _) => { if (!_restoring) Dismiss(); };
        Closed += (_, _) => { _closed = true; _lifetime.Cancel(); _lifetime.Dispose(); };
    }

    public void ShowAt(Win32.POINT anchor)
    {
        PointerPopup.Show(this, anchor);
        if (!Tiles.IsKeyboardFocusWithin) CloseButton.Focus();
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
        if (Keyboard.FocusedElement is not Button { Tag: RecycledItem } tile) return;
        if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        var orderedTiles = Tiles.Children.OfType<Button>().OrderBy(button => button.TabIndex).ToArray();
        int count = orderedTiles.Length;
        int index = tile.TabIndex - 1;
        int next = e.Key switch
        {
            Key.Home => 0, Key.End => count - 1,
            Key.Left or Key.Up => (index + count - 1) % count,
            _ => (index + 1) % count,
        };
        orderedTiles[next].Focus();
        e.Handled = true;
    }

    private async Task RefreshAsync(string? message = null)
    {
        if (_closed || _busy) return;
        SetBusy(true);
        Tiles.Children.Clear();
        Empty.Visibility = Visibility.Visible;
        EmptyTitle.Text = "Checking the Recycle Bin…";
        EmptyDetail.Text = "";
        try
        {
            var items = await _load(_lifetime.Token);
            if (_closed) return;
            int count = Math.Min(items.Count, Positions.Length);
            var slots = new Button?[9];
            for (int index = 0; index < count; index++)
            {
                int position = Positions[(index * Positions.Length + count / 2) / count];
                slots[position] = MakeTile(items[index], index + 1);
            }
            foreach (var slot in slots) Tiles.Children.Add((UIElement?)slot ?? new Border());
            Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyTitle.Text = "Nothing to restore";
            EmptyDetail.Text = "Items in the Recycle Bin appear here.";
            Announce(message ?? (count == 0 ? "" : ReadyText));
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception ex) when (ex is COMException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!_closed)
            {
                EmptyTitle.Text = "The Recycle Bin is unavailable";
                EmptyDetail.Text = "Refresh to try again.";
                Announce(message ?? "");
            }
        }
        finally { SetBusy(false); }
        if (!_closed && IsActive) (Tiles.Children.OfType<Button>().FirstOrDefault(tile => tile.TabIndex == 1) ?? RefreshButton).Focus();
    }

    private Button MakeTile(RecycledItem item, int order)
    {
        var tile = new Button
        {
            Tag = item, Style = (Style)FindResource("Orbit.Button.Standard"), Margin = new Thickness(3),
            Padding = new Thickness(7, 4, 7, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch, TabIndex = order,
            ToolTip = $"Restore {item.Name}\n{item.OriginalFolder}\nDeleted {item.DeletedAt:g}",
        };
        var labels = new StackPanel();
        labels.Children.Add(new TextBlock { Text = item.IsFolder ? "\uE8B7" : "\uE8A5", Style = (Style)FindResource("Orbit.Glyph"),
            FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left });
        labels.Children.Add(new TextBlock { Text = item.Name, Style = (Style)FindResource("Orbit.Text.BodyStrong"), FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        string folder = System.IO.Path.GetFileName(item.OriginalFolder);
        labels.Children.Add(new TextBlock { Text = folder.Length == 0 ? item.OriginalFolder : folder, Style = (Style)FindResource("Orbit.Text.Caption"),
            FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        tile.Content = labels;
        AutomationProperties.SetName(tile, $"Restore {item.Name}");
        AutomationProperties.SetHelpText(tile, $"Original folder {item.OriginalFolder}. Deleted {item.DeletedAt:g}.");
        tile.Click += async (_, _) => await RestoreAsync(item);
        return tile;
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
            case RecycleRestore.Restored: await RefreshAsync($"Restored {item.Name}."); break;
            case RecycleRestore.Missing: await RefreshAsync("That item is no longer in the Recycle Bin."); break;
            case RecycleRestore.NameConflict: Announce("That name is already in use in the original folder. Move or rename the existing item and try again."); break;
            default: Announce("Windows couldn’t confirm the restore. Open Recycle Bin to check the item."); break;
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (_closed) return;
        Tiles.IsEnabled = RefreshButton.IsEnabled = OpenBinButton.IsEnabled = !busy;
    }

    private void Announce(string text)
    {
        Status.Text = text;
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
