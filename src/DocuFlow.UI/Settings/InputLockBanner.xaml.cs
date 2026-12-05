using System.Windows;
using System.Windows.Interop;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.Settings;

public partial class InputLockBanner : Window
{
    public InputLockBanner(string shortcut, bool lockMouse, bool trial)
    {
        InitializeComponent();
        Heading.Text = lockMouse ? "Keyboard and mouse locked" : "Keyboard locked";
        Hint.Text = $"Press {shortcut} or hold Esc for 3 seconds to unlock." +
                    (trial ? " This test ends automatically." : "");
        Unlock.Visibility = lockMouse ? Visibility.Collapsed : Visibility.Visible;
    }

    public void ShowAt(Win32.POINT anchor)
    {
        var monitor = ScreenInfo.MonitorAt(anchor);
        if (monitor.WorkArea.Width <= 16)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Show();
            return;
        }
        Width = Math.Min(Width, (monitor.WorkArea.Width - 16) / monitor.Scale);
        var handle = new WindowInteropHelper(this).EnsureHandle();
        Win32.AddExStyle(handle, Win32.WS_EX_NOACTIVATE);
        Loaded += (_, _) =>
        {
            int width = (int)Math.Round(ActualWidth * monitor.Scale);
            int height = (int)Math.Round(ActualHeight * monitor.Scale);
            Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, monitor.WorkArea.Left + (monitor.WorkArea.Width - width) / 2,
                monitor.WorkArea.Bottom - height - (int)Math.Round(20 * monitor.Scale), width, height, Win32.SWP_NOACTIVATE);
        };
        Show();
    }

    private void OnUnlock(object sender, RoutedEventArgs e) => Close();
}
