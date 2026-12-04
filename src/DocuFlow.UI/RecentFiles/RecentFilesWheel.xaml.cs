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

namespace DocuFlow.UI.RecentFiles;

public enum RecentFileOpen { Opened, Revealed, Missing, Failed }

public partial class RecentFilesWheel : Window
{
    private static readonly int[] Positions = [1, 2, 5, 8, 7, 6, 3, 0];
    private readonly Func<CancellationToken, Task<IReadOnlyList<RecentFile>>> _load;
    private readonly Func<RecentFile, CancellationToken, Task<RecentFileOpen>> _open;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _closing, _closed, _dragging, _busy;
    private Point _pressAt;
    private Button? _pressed;

    public RecentFilesWheel(Func<CancellationToken, Task<IReadOnlyList<RecentFile>>> load,
        Func<RecentFile, CancellationToken, Task<RecentFileOpen>> open)
    {
        _load = load;
        _open = open;
        InitializeComponent();
        Loaded += async (_, _) => await RefreshAsync();
        Deactivated += (_, _) => { if (!_dragging) Dismiss(); };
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
        if (Keyboard.FocusedElement is not Button button || button.Tag is not RecentFile) return;
        if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
        int current = Array.IndexOf(Positions, Tiles.Children.IndexOf(button));
        if (current < 0 || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        int count = Tiles.Children.OfType<Button>().Count();
        int next = e.Key switch
        {
            Key.Home => 0, Key.End => count - 1,
            Key.Left or Key.Up => (current + count - 1) % count,
            _ => (current + 1) % count,
        };
        ((Button)Tiles.Children[Positions[next]]).Focus();
        e.Handled = true;
    }

    private async Task RefreshAsync(string? notice = null)
    {
        if (_closed || _busy || _dragging) return;
        _busy = true;
        string? focused = ((Keyboard.FocusedElement as Button)?.Tag as RecentFile)?.Path;
        Tiles.Children.Clear();
        Empty.Visibility = Visibility.Visible;
        EmptyTitle.Text = "Finding recent files…";
        EmptyDetail.Text = "";
        EmptyRefresh.Visibility = Visibility.Collapsed;
        Status.Visibility = Visibility.Hidden;
        try
        {
            var files = await _load(_lifetime.Token);
            if (_closed) return;
            Render(files);
            if (notice is not null) Announce(notice);
            if (IsActive)
            {
                var restored = Tiles.Children.OfType<Button>().FirstOrDefault(tile => tile.Tag is RecentFile file &&
                    string.Equals(file.Path, focused, StringComparison.OrdinalIgnoreCase));
                (restored ?? Tiles.Children[Positions[0]] as Button ?? EmptyRefresh).Focus();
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
        int count = Math.Min(files.Count, Positions.Length);
        for (int position = 0; position < 9; position++)
        {
            int index = Array.IndexOf(Positions, position);
            if (index >= 0 && index < count) Tiles.Children.Add(MakeTile(files[index], index + 1));
            else Tiles.Children.Add(position == 4 && count > 0 ? MakeCenter(count) : new Border());
        }
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = "No recent files";
        EmptyDetail.Text = "Open or save a file, or download one to your Downloads folder.";
        EmptyRefresh.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = "Choose to open, or drag to copy.";
        Status.Visibility = count == 0 ? Visibility.Hidden : Visibility.Visible;
        UIElementAutomationPeer.CreatePeerForElement(EmptyTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private Button MakeTile(RecentFile file, int order)
    {
        string source = file.Source switch { RecentFileSource.Downloads => "Downloads", RecentFileSource.DocuFlow => "Saved by DocuFlow", _ => "Windows recent" };
        string action = file.OpenInExplorer ? "Show in File Explorer" : "Open";
        var tile = new Button
        {
            Tag = file, Style = (Style)FindResource("Orbit.Button.Standard"), Margin = new Thickness(3),
            Padding = new Thickness(7, 4, 7, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch, TabIndex = order,
            ToolTip = $"{action} {file.Name}\n{file.Path}",
        };
        var labels = new StackPanel();
        labels.Children.Add(new TextBlock { Text = "\uE8A5", Style = (Style)FindResource("Orbit.Glyph"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left });
        labels.Children.Add(new TextBlock { Text = file.Name, Style = (Style)FindResource("Orbit.Text.BodyStrong"), FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        labels.Children.Add(new TextBlock { Text = file.OpenInExplorer ? "Show in Explorer" : source,
            Style = (Style)FindResource("Orbit.Text.Caption"), FontSize = 11, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis });
        tile.Content = labels;
        AutomationProperties.SetName(tile, $"{action} {file.Name}");
        AutomationProperties.SetHelpText(tile, $"{source}. Drag to copy the file.");
        tile.Click += async (_, _) => await OpenAsync(file);
        tile.PreviewMouseLeftButtonDown += (_, e) => { _pressed = tile; _pressAt = e.GetPosition(this); };
        tile.PreviewMouseLeftButtonUp += (_, _) => _pressed = null;
        tile.PreviewMouseMove += (_, e) => StartDrag(tile, file, e);
        return tile;
    }

    private StackPanel MakeCenter(int count)
    {
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(new TextBlock { Text = count == 1 ? "1 file" : $"{count} files", Style = (Style)FindResource("Orbit.Text.Caption"), TextAlignment = TextAlignment.Center });
        var refresh = new Button
        {
            Content = "Refresh", Style = (Style)FindResource("Orbit.Button.Link"), HorizontalAlignment = HorizontalAlignment.Center, TabIndex = 9,
        };
        refresh.Click += OnRefresh;
        center.Children.Add(refresh);
        return center;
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
        tile.ReleaseMouseCapture(); // Prevent a click after the drop or Escape.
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
