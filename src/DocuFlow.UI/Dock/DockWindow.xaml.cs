using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using DocuFlow.Infrastructure;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.Launchers;

public sealed record LaunchChoice(string Name, string Glyph, string Detail, Action Run);

public partial class DockWindow : Window
{
    private readonly Action _manage;
    private bool _closing;

    public DockWindow(IReadOnlyList<DockPin> pins, Action<DockPin> open, Action manage)
        : this("Dock", "Manage pins", pins.Select(pin => new LaunchChoice(pin.Name, DockGlyph(pin.Kind), pin.Target, () => open(pin))), manage)
    {
    }

    public DockWindow(string title, string manageText, IEnumerable<LaunchChoice> choices, Action manage)
    {
        InitializeComponent();
        Title = $"DocuFlow {title}";
        LauncherTitle.Text = title;
        ManageButton.Content = manageText;
        _manage = manage;
        foreach (var choice in choices)
        {
            var row = new DockPanel();
            var glyph = new TextBlock { Text = choice.Glyph, Style = (Style)FindResource("Orbit.Glyph"), Margin = new Thickness(0, 0, 10, 0) };
            row.Children.Add(glyph);
            row.Children.Add(new TextBlock { Text = choice.Name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button
            {
                Content = row, Style = (Style)FindResource("Orbit.Button.Subtle"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = choice.Detail,
            };
            AutomationProperties.SetName(button, $"Open {choice.Name}");
            button.Click += (_, _) => CloseThen(choice.Run);
            Pins.Children.Add(button);
        }
        Deactivated += (_, _) => CloseThen(null);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
        _closing = !e.Cancel;
    }

    internal static string DockGlyph(DockPinKind kind) => kind switch
    {
        DockPinKind.App => "\uE7F4",
        DockPinKind.Website => "\uE774",
        _ => "\uE8B7",
    };

    public void ShowAt(Win32.POINT anchor)
    {
        var monitor = ScreenInfo.MonitorAt(anchor);
        var work = monitor.WorkArea;
        // Select the monitor before WPF lays out the popup at its DPI.
        var handle = new WindowInteropHelper(this).EnsureHandle();
        Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, anchor.X, anchor.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        MaxHeight = Math.Max(1, Math.Min(530, work.Height / monitor.Scale - 12));
        MaxWidth = Math.Max(1, work.Width / monitor.Scale - 12);
        Opacity = 0;
        Show();
        UpdateLayout();
        double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? monitor.Scale;
        int width = (int)Math.Ceiling(ActualWidth * scale), height = (int)Math.Ceiling(ActualHeight * scale);
        int x = Math.Clamp(anchor.X - width / 2, work.Left, Math.Max(work.Left, work.Right - width));
        int y = Math.Clamp(anchor.Y - height / 2, work.Top, Math.Max(work.Top, work.Bottom - height));
        Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE);
        Opacity = 1;
        Activate();
        Win32.SetForegroundWindow(handle);
        if (Pins.Children.Count > 0) ((Button)Pins.Children[0]).Focus();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseThen(null);
            return;
        }
        if (e.Handled || Keyboard.FocusedElement is not Button button) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (!e.IsRepeat) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return;
        }
        int index = Pins.Children.IndexOf(button), count = Pins.Children.Count;
        if (index < 0 || e.Key is not (Key.Up or Key.Down or Key.Home or Key.End)) return;
        e.Handled = true;
        int next = e.Key switch
        {
            Key.Home => 0,
            Key.End => count - 1,
            Key.Up => (index + count - 1) % count,
            _ => (index + 1) % count,
        };
        ((Button)Pins.Children[next]).Focus();
    }

    private void OnManage(object sender, RoutedEventArgs e) => CloseThen(_manage);

    public void Dismiss() => CloseThen(null);

    private void CloseThen(Action? action)
    {
        if (_closing) return;
        _closing = true;
        Close();
        action?.Invoke();
    }
}
