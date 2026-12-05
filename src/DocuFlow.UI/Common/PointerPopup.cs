using System.Windows;
using System.Windows.Interop;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.Common;

internal static class PointerPopup
{
    public static void Show(Window window, Win32.POINT anchor, Action? beforeReveal = null)
    {
        var monitor = ScreenInfo.MonitorAt(anchor);
        var work = monitor.WorkArea;
        // Select the monitor before WPF lays out the popup at its DPI.
        var handle = new WindowInteropHelper(window).EnsureHandle();
        Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, anchor.X, anchor.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        window.MaxHeight = Math.Max(1, Math.Min(530, work.Height / monitor.Scale - 12));
        window.MaxWidth = Math.Max(1, work.Width / monitor.Scale - 12);
        window.Opacity = 0;
        window.Show();
        window.UpdateLayout();
        double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? monitor.Scale;
        int width = (int)Math.Ceiling(window.ActualWidth * scale), height = (int)Math.Ceiling(window.ActualHeight * scale);
        int x = Math.Clamp(anchor.X - width / 2, work.Left, Math.Max(work.Left, work.Right - width));
        int y = Math.Clamp(anchor.Y - height / 2, work.Top, Math.Max(work.Top, work.Bottom - height));
        Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE);
        beforeReveal?.Invoke();
        window.Opacity = 1;
        window.Activate();
        Win32.SetForegroundWindow(handle);
    }
}
