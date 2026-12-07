using System.Windows;
using System.Windows.Interop;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.Settings;

public partial class SnippetSuggestionWindow : Window
{
    public SnippetSuggestionWindow(string text)
    {
        InitializeComponent();
        Suggestion.Text = text;
    }

    public void ShowAt(Point caret)
    {
        var anchor = new Win32.POINT((int)caret.X, (int)caret.Y);
        var monitor = ScreenInfo.MonitorAt(anchor);
        var work = monitor.WorkArea;
        Suggestion.MaxWidth = Math.Max(1, Math.Min(308, work.Width / monitor.Scale - 90));
        var handle = new WindowInteropHelper(this).EnsureHandle();
        Win32.AddExStyle(handle, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW);
        Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, anchor.X, anchor.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        Opacity = 0;
        Show();
        UpdateLayout();
        double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? monitor.Scale;
        int width = (int)Math.Ceiling(ActualWidth * scale), height = (int)Math.Ceiling(ActualHeight * scale);
        int x = Math.Clamp(anchor.X, work.Left, Math.Max(work.Left, work.Right - width));
        int y = anchor.Y + 5;
        if (y + height > work.Bottom) y = anchor.Y - height - (int)(22 * scale);
        Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, x, Math.Max(work.Top, y), 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        Opacity = 1;
    }

    private void OnDismiss(object sender, RoutedEventArgs e) => Close();
}
