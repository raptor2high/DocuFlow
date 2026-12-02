using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DocuFlow.Windows.Interop;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private HwndSource? _settingsSource;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _settingsSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        ApplyBackdrop();
    }

    private void ApplyBackdrop()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) ||
            _settingsSource is not { CompositionTarget: { } target } source)
            return;

        bool enabled = !ThemeManager.Current.HighContrast;
        int dark = ThemeManager.Current.IsDark ? 1 : 0;
        int material = enabled ? Win32.DWMSBT_TRANSIENTWINDOW : Win32.DWMSBT_NONE;
        Win32.DwmSetWindowAttribute(source.Handle, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        var margins = enabled ? new Win32.DwmMargins(-1, -1, -1, -1) : default;
        bool acrylic = Win32.DwmSetWindowAttribute(source.Handle, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref material, sizeof(int)) >= 0 &&
            Win32.DwmExtendFrameIntoClientArea(source.Handle, in margins) >= 0 && enabled;
        if (enabled && !acrylic)
        {
            material = Win32.DWMSBT_NONE;
            margins = default;
            Win32.DwmSetWindowAttribute(source.Handle, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref material, sizeof(int));
            Win32.DwmExtendFrameIntoClientArea(source.Handle, in margins);
        }

        target.BackgroundColor = Colors.Transparent;
        BackdropTint.Opacity = acrylic ? 0.64 : 1;
        NavigationTint.Opacity = acrylic ? 0.46 : 1;
    }
}
