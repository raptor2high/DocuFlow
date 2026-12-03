using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DocuFlow.Windows.Interop;

namespace DocuFlow.UI;

internal static class WindowBackdrop
{
    /// <summary>Applies Windows Desktop Acrylic with a solid fallback for a regular DocuFlow window.</summary>
    public static void Attach(Window window)
    {
        void Update()
        {
            if (Apply(window))
            {
                var tint = new SolidColorBrush(ThemeManager.Token("SurfaceBase")) { Opacity = 0.64 };
                tint.Freeze();
                window.Background = tint;
            }
            else
            {
                window.SetResourceReference(Window.BackgroundProperty, "Orbit.SurfaceBase");
            }
        }

        window.SourceInitialized += (_, _) =>
        {
            ThemeManager.Current.Changed += Update;
            Update();
        };
        window.Closed += (_, _) => ThemeManager.Current.Changed -= Update;
    }

    /// <returns>Whether to let the desktop backdrop show through the window's own tint.</returns>
    public static bool Apply(Window window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) ||
            HwndSource.FromHwnd(new WindowInteropHelper(window).Handle) is not { CompositionTarget: { } target } source)
            return false;

        int dark = ThemeManager.Current.IsDark ? 1 : 0;
        Win32.DwmSetWindowAttribute(source.Handle, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        if (ThemeManager.Current.GlassEnabled)
        {
            int material = Win32.DWMSBT_TRANSIENTWINDOW;
            var margins = new Win32.DwmMargins(-1, -1, -1, -1);
            if (Win32.DwmSetWindowAttribute(source.Handle, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref material, sizeof(int)) >= 0 &&
                Win32.DwmExtendFrameIntoClientArea(source.Handle, in margins) >= 0)
            {
                target.BackgroundColor = Colors.Transparent;
                return true;
            }
        }

        int solid = Win32.DWMSBT_NONE;
        Win32.DwmSetWindowAttribute(source.Handle, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref solid, sizeof(int));
        Win32.DwmExtendFrameIntoClientArea(source.Handle, default);
        return false;
    }
}
