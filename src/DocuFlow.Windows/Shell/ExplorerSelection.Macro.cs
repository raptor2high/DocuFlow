using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DocuFlow.Windows.Shell;

public static partial class ExplorerSelection
{
    private static Task<IReadOnlyList<string>?>? _macroSelectionLookup;
    public static bool CanReadMacroSelection => ClassOf(GetForegroundWindow()) == "CabinetWClass";

    /// <summary>Reads selected files only while the same Explorer file list is in focus.</summary>
    public static async Task<IReadOnlyList<string>?> FromFocusedFileListAsync()
    {
        IntPtr window = GetForegroundWindow();
        if (_macroSelectionLookup is { IsCompleted: false } || ClassOf(window) != "CabinetWClass")
            return null;

        IntPtr tab = VisibleMacroTab(window);
        if (tab == new IntPtr(-1)) return null;
        bool SameView() => GetForegroundWindow() == window && VisibleMacroTab(window) == tab;
        var lookup = Task.Run<IReadOnlyList<string>?>(async () =>
        {
            try
            {
                if (!SameView() || !IsMacroViewFocused(window)) return null;
                var paths = await ReadOnShellThread(() =>
                {
                    if (!SameView()) return [];
                    dynamic? view = FindShellView(window, "CabinetWClass", tab, requireExactTab: true, out _);
                    var selected = new List<string>();
                    if (view is not null)
                        foreach (dynamic item in view.Document.SelectedItems())
                            if (item.Path is string path && Path.IsPathFullyQualified(path)) selected.Add(path);
                    return selected.ToArray();
                }).ConfigureAwait(false);
                return SameView() && IsMacroViewFocused(window) ? paths : null;
            }
            catch (Exception ex)
            {
                Diagnostics.Write($"Reading macro selection: {ex.Message}");
                return null;
            }
        });
        _macroSelectionLookup = lookup;
        try { return await lookup.WaitAsync(TimeSpan.FromMilliseconds(900)); }
        catch (TimeoutException) { return null; }
    }

    private static bool IsMacroViewFocused(IntPtr window)
    {
        if (ForegroundFolderView() is { } view && view.Window == window)
            return IsItemListFocused(view.ProcessId);

        // Explorer can give focus to its top-level window while an active selection remains visible.
        var focus = AutomationElement.FocusedElement?.Current;
        return focus?.ControlType == ControlType.Window && new IntPtr(focus.Value.NativeWindowHandle) == window;
    }

    private static IntPtr VisibleMacroTab(IntPtr window)
    {
        if (ForegroundFolderView() is { } view && view.Window == window) return view.Tab;

        IntPtr visible = IntPtr.Zero;
        IntPtr tab = IntPtr.Zero;
        while ((tab = FindWindowEx(window, tab, "ShellTabWindowClass", null)) != IntPtr.Zero)
        {
            if (!IsWindowVisible(tab)) continue;
            if (visible != IntPtr.Zero) return new IntPtr(-1); // Do not guess between two visible views.
            visible = tab;
        }
        return visible;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
}
