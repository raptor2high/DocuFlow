using System.Runtime.InteropServices;
using System.Windows.Automation;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

public static partial class ExplorerSelection
{
    /// <summary>Cheap focus check for the keyboard hook. COM and accessibility queries happen off the input path.</summary>
    internal static (IntPtr Window, IntPtr Focus)? GetPasteFocus()
    {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        const uint menuOrMove = 0x1e;
        if (!GetGUIThreadInfo(0, ref info) || (info.Flags & menuOrMove) != 0 || info.Caret != IntPtr.Zero ||
            ClassOf(info.Active) != "CabinetWClass" || ClassOf(info.Focus) is not ("DirectUIHWND" or "SysListView32"))
            return null;
        return (info.Active, info.Focus);
    }

    public static async Task<string?> ReadPasteFolderAsync(ExplorerPasteShortcut.Request request)
    {
        try
        {
            if (!IsPasteFocusCurrent(request) || GetFolderView(request.Focus) is not { } focus || focus.Window != request.Window ||
                !IsItemListFocused(focus.ProcessId))
                return null;
            string? folder = await ReadOnShellThread(() =>
            {
                if (!IsPasteFocusCurrent(request)) return null;
                dynamic? view = FindShellView(focus.Window, focus.WindowClass, focus.Tab, requireExactTab: true, out _);
                return view is null ? null : (string?)view.Document.Folder.Self.Path;
            }).ConfigureAwait(false);
            if (!Path.IsPathFullyQualified(folder ?? "") || !Directory.Exists(folder)) return null;
            bool sameFileList = await Task.Run(() => IsPasteFocusCurrent(request) && IsItemListFocused(focus.ProcessId)).ConfigureAwait(false);
            return sameFileList ? folder : null;
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"Explorer paste folder: {ex.Message}");
            return null;
        }
    }

    public static bool IsPasteFocusCurrent(ExplorerPasteShortcut.Request request) =>
        GetPasteFocus() == (request.Window, request.Focus);

    internal static IntPtr FocusedChild(IntPtr window)
    {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(0, ref info) && info.Active == window ? info.Focus : IntPtr.Zero;
    }

    internal static System.Windows.Point? FocusedCaret(IntPtr window, IntPtr focus)
    {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(0, ref info) || info.Active != window || info.Focus != focus || info.Caret == IntPtr.Zero)
            return null;
        var point = new Win32.POINT(info.CaretRect.Right, info.CaretRect.Bottom);
        return ClientToScreen(info.Caret, ref point) ? new System.Windows.Point(point.X, point.Y) : null;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr window, ref Win32.POINT point);

    internal static bool IsExplorerListFocused(IntPtr window) =>
        GetFolderView(FocusedChild(window)) is { } view && view.Window == window && IsItemListFocused(view.ProcessId);

    private static bool IsItemListFocused(uint processId)
    {
        var element = AutomationElement.FocusedElement;
        if (element is null) return false;
        var current = element.Current;
        var type = current.ControlType;
        return current.ProcessId == processId && !current.IsOffscreen &&
            (type == ControlType.List || type == ControlType.DataGrid ||
             type == ControlType.ListItem || type == ControlType.DataItem);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public uint Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Win32.RECT CaretRect;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
}
