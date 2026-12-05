using System.Runtime.InteropServices;

namespace DocuFlow.Windows.Shell;

public static partial class ExplorerSelection
{
    // Use the real desktop shell view, even if an Explorer folder is in front.
    // FWF_NOICONS is a desktop-only folder flag.
    public static unsafe bool? DesktopIconsVisible(bool? show = null)
    {
        const uint noIcons = 0x1000;
        IntPtr browser = IntPtr.Zero, view = IntPtr.Zero, folder = IntPtr.Zero;
        object? desktop = null;
        try
        {
            desktop = FindShellView(IntPtr.Zero, "Progman", IntPtr.Zero, false, out _);
            if (desktop is null || (browser = QueryShellBrowser(desktop)) == IntPtr.Zero) return null;
            var queryView = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)(*(IntPtr**)browser)[15];
            if (queryView(browser, &view) < 0 || view == IntPtr.Zero ||
                Marshal.QueryInterface(view, in FolderView2Id, out folder) < 0 || folder == IntPtr.Zero) return null;

            var methods = *(IntPtr**)folder;
            var setFlags = (delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)methods[24];
            var getFlags = (delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)methods[25];
            if (show is { } visible && setFlags(folder, noIcons, visible ? 0 : noIcons) < 0) return null;
            uint flags;
            return getFlags(folder, &flags) >= 0 ? (flags & noIcons) == 0 : null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return null;
        }
        finally
        {
            if (folder != IntPtr.Zero) Marshal.Release(folder);
            if (view != IntPtr.Zero) Marshal.Release(view);
            if (browser != IntPtr.Zero) Marshal.Release(browser);
            if (desktop is not null && Marshal.IsComObject(desktop)) Marshal.ReleaseComObject(desktop);
        }
    }
}
