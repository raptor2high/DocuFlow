using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.Peek;

public partial class PeekWindow : Window
{
    private static readonly TimeSpan OpeningDuration = TimeSpan.FromMilliseconds(250);
    private readonly IReadOnlyList<PeekItem> _items;
    private readonly Func<PeekItem, bool> _open, _reveal;
    private readonly Action<string> _copy;
    private readonly Func<PeekItem, Window, bool> _note;
    private CancellationTokenSource? _load;
    private EventHandler? _openingFrame;
    private int _itemIndex;
    private uint _page, _pages;
    private bool _heldSpace, _closing, _closed, _noting, _playing;

    public PeekWindow(IReadOnlyList<PeekItem> items, Func<PeekItem, bool> open, Func<PeekItem, bool> reveal, Action<string> copy,
        Func<PeekItem, Window, bool> note)
    {
        _items = items;
        _open = open;
        _reveal = reveal;
        _copy = copy;
        _note = note;
        InitializeComponent();
        _heldSpace = Win32.IsDown(KeyInterop.VirtualKeyFromKey(Key.Space));
        Loaded += async (_, _) => await LoadItemAsync();
        Deactivated += (_, _) => { if (!_noting) Dismiss(); };
        Closed += (_, _) =>
        {
            StopOpeningAnimation();
            _closed = true;
            _load?.Cancel();
            ResetPlayer();
        };
    }

    public void Open(Win32.POINT? origin = null, IntPtr sourceWindow = default)
    {
        bool reduceMotion = ThemeManager.Current.AnimationsSuppressed;
        Win32.POINT? placement = origin;
        if (placement is null && Win32.GetWindowRect(sourceWindow, out var source))
            placement = new(source.Left + source.Width / 2, source.Top + source.Height / 2);

        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1,
            reduceMotion ? TimeSpan.FromMilliseconds(80) : OpeningDuration));
        if (placement is { } point)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            PrepareOpening(point, expand: origin.HasValue && !reduceMotion);
        }
        Show();
        Activate();
        Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Focus();
    }

    private void PrepareOpening(Win32.POINT point, bool expand)
    {
        var monitor = ScreenInfo.MonitorAt(point);
        var work = monitor.WorkArea;
        if (work.Width <= 0 || work.Height <= 0)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }
        int width = Math.Min(work.Width, (int)Math.Round(Width * monitor.Scale));
        int height = Math.Min(work.Height, (int)Math.Round(Height * monitor.Scale));
        int left = work.Left + (work.Width - width) / 2;
        int top = work.Top + (work.Height - height) / 2;
        IntPtr handle = new WindowInteropHelper(this).EnsureHandle();
        if (!expand)
        {
            MoveFrame(handle, left, top, width, height);
            return;
        }

        double minWidth = MinWidth, minHeight = MinHeight;
        MinWidth = MinHeight = 0;
        const double startScale = 0.28;
        int startWidth = (int)Math.Round(width * startScale), startHeight = (int)Math.Round(height * startScale);
        int startLeft = Math.Clamp(point.X - startWidth / 2, work.Left, work.Right - startWidth);
        int startTop = Math.Clamp(point.Y - startHeight / 2, work.Top, work.Bottom - startHeight);
        var contentScale = new ScaleTransform(startScale, startScale);
        Surface.LayoutTransform = contentScale;
        MoveFrame(handle, startLeft, startTop, startWidth, startHeight);

        TimeSpan? startTime = null;
        _openingFrame = (_, args) =>
        {
            var frameTime = ((RenderingEventArgs)args).RenderingTime;
            startTime ??= frameTime;
            double progress = Math.Clamp((frameTime - startTime.Value) / OpeningDuration, 0, 1);
            double eased = 1 - (1 - progress) * (1 - progress);
            contentScale.ScaleX = contentScale.ScaleY = startScale + (1 - startScale) * eased;
            MoveFrame(handle, Blend(startLeft, left, eased), Blend(startTop, top, eased),
                Blend(startWidth, width, eased), Blend(startHeight, height, eased));
            if (progress < 1) return;
            StopOpeningAnimation();
            MinWidth = minWidth;
            MinHeight = minHeight;
        };
        CompositionTarget.Rendering += _openingFrame;
    }

    private static int Blend(int start, int end, double progress) => start + (int)Math.Round((end - start) * progress);

    private static void MoveFrame(IntPtr handle, int left, int top, int width, int height) =>
        Win32.SetWindowPos(handle, IntPtr.Zero, left, top, width, height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);

    private void StopOpeningAnimation()
    {
        if (_openingFrame is null) return;
        CompositionTarget.Rendering -= _openingFrame;
        _openingFrame = null;
        Surface.LayoutTransform = Transform.Identity;
    }

    public void Dismiss()
    {
        if (!_closing && !_closed) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
        _closing = !e.Cancel;
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (e.Key == Key.Space) _heldSpace = false;
        base.OnPreviewKeyUp(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); return; }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Space)
        {
            e.Handled = true;
            if (!_heldSpace && !e.IsRepeat) Dismiss();
        }
        else if (_items.Count > 1 && e.Key is Key.Left or Key.Right && Keyboard.FocusedElement != ReadableText)
        {
            e.Handled = true;
            ChangeItem(e.Key == Key.Left ? -1 : 1);
        }
    }

    private PeekItem Current => _items[_itemIndex];

    private async Task LoadItemAsync()
    {
        _load?.Cancel();
        using var request = new CancellationTokenSource();
        var cancellation = request.Token;
        _load = request;
        var item = Current;
        uint page = _page;
        ResetPlayer();
        ItemName.Text = Title = item.Name;
        Details.Text = "";
        OpenButton.IsEnabled = Path.IsPathFullyQualified(item.Path) || item.IsKnownSystemItem;
        RevealButton.IsEnabled = Path.IsPathFullyQualified(item.Path) && Path.GetDirectoryName(item.Path) is not null;
        ItemCounter.Text = $"{_itemIndex + 1} / {_items.Count}";
        FileNavigation.Visibility = _items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        PreviousFile.IsEnabled = _itemIndex > 0;
        NextFile.IsEnabled = _itemIndex < _items.Count - 1;
        PreviousPage.IsEnabled = NextPage.IsEnabled = false;
        Status.Text = "Loading preview…";
        Footer.Text = _items.Count > 1 ? "← / → to browse · Space or Esc to close" : "Space or Esc to close";
        Picture.Source = null;
        ReadableText.Clear();
        Picture.Visibility = ReadableText.Visibility = CopyButton.Visibility = FallbackGlyph.Visibility = Visibility.Collapsed;
        StatusPanel.Visibility = Visibility.Visible;
        try
        {
            var content = await Task.Run(() => PeekContent.LoadAsync(item, page, cancellation), cancellation)
                .WaitAsync(TimeSpan.FromSeconds(5), cancellation);
            if (request.IsCancellationRequested || _closed) return;
            Details.Text = content.Details;
            if (content.Image is { } image)
            {
                Picture.MaxWidth = content.IconOnly ? 188 : double.PositiveInfinity;
                Picture.MaxHeight = content.IconOnly ? 188 : double.PositiveInfinity;
                Picture.Source = image;
                Picture.Visibility = Visibility.Visible;
                StatusPanel.Visibility = Visibility.Collapsed;
            }
            else if (content.Text is { } text)
            {
                ReadableText.Text = text;
                ReadableText.ScrollToHome();
                ReadableText.Visibility = Visibility.Visible;
                if (text.Length > 0) CopyButton.Visibility = Visibility.Visible;
                StatusPanel.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                Status.Text = "This file is empty.";
            }
            else if (content.Media)
            {
                Player.Source = new Uri(item.Path);
                Player.Visibility = PlayButton.Visibility = Visibility.Visible;
                Status.Text = "Select Play to preview media.";
            }
            else
            {
                FallbackGlyph.Text = item.Folder ? "\uE8B7" : "\uE8A5";
                FallbackGlyph.Visibility = Visibility.Visible;
                Status.Text = content.Message ?? item.Name;
            }
            if (content.Message is { } message) Footer.Text = message;
            _pages = content.Pages;
            DocumentNavigation.Visibility = _pages > 1 ? Visibility.Visible : Visibility.Collapsed;
            PageLabel.Text = $"Page {_page + 1} of {_pages}";
            PreviousPage.IsEnabled = _page > 0;
            NextPage.IsEnabled = _pages > 0 && _page < _pages - 1;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (TimeoutException)
        {
            request.Cancel();
            if (!_closed && _load == request) Status.Text = "This preview took too long. You can still open the item.";
        }
        finally { if (_load == request) _load = null; }
    }

    private async void ChangeItem(int delta)
    {
        int next = _itemIndex + delta;
        if (next < 0 || next >= _items.Count) return;
        _itemIndex = next;
        _page = _pages = 0;
        DocumentNavigation.Visibility = Visibility.Collapsed;
        await LoadItemAsync();
    }

    private async void ChangePage(int delta)
    {
        long next = (long)_page + delta;
        if (next < 0 || next >= _pages || _load is not null) return;
        _page = (uint)next;
        await LoadItemAsync();
    }

    private void ResetPlayer()
    {
        bool hadSource = Player.Source is not null;
        Player.Source = null;
        if (hadSource) Player.Close();
        Player.Visibility = PlayButton.Visibility = Visibility.Collapsed;
        _playing = false;
        PlayButton.Content = "Play";
    }

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        if (_playing) Player.Pause();
        else
        {
            Player.Play();
            StatusPanel.Visibility = Visibility.Collapsed;
        }
        _playing = !_playing;
        PlayButton.Content = _playing ? "Pause" : "Play";
    }

    private void OnMediaEnded(object sender, RoutedEventArgs e)
    {
        Player.Stop();
        _playing = false;
        PlayButton.Content = "Play";
    }

    private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (_closed || Player.Source is null) return;
        ResetPlayer();
        StatusPanel.Visibility = Visibility.Visible;
        Status.Text = "Windows can’t play this file in Peek. Try opening it in its app.";
    }

    private void OnPreviousPage(object sender, RoutedEventArgs e) => ChangePage(-1);
    private void OnNextPage(object sender, RoutedEventArgs e) => ChangePage(1);
    private void OnPreviousFile(object sender, RoutedEventArgs e) => ChangeItem(-1);
    private void OnNextFile(object sender, RoutedEventArgs e) => ChangeItem(1);
    private void OnOpen(object sender, RoutedEventArgs e) => RunShellAction(_open, "Couldn’t open this item.");
    private void OnReveal(object sender, RoutedEventArgs e) => RunShellAction(_reveal, "Couldn’t show this item in File Explorer.");

    private void RunShellAction(Func<PeekItem, bool> action, string failure)
    {
        if (action(Current)) Dismiss();
        else Footer.Text = failure;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            _copy(ReadableText.SelectionLength > 0 ? ReadableText.SelectedText : ReadableText.Text);
            Footer.Text = "Text copied";
        }
        catch (System.Runtime.InteropServices.COMException) { Footer.Text = "Couldn’t copy. Try again."; }
    }

    private void OnNote(object sender, RoutedEventArgs e)
    {
        _noting = true;
        try { if (_note(Current, this)) Footer.Text = "Note saved"; }
        finally { _noting = false; }
    }
}
