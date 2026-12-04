using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

public static partial class ExplorerSelection
{
    private readonly record struct FolderViewLocation(IntPtr Window, IntPtr FolderView, IntPtr Tab, uint ProcessId, string WindowClass);
    private static Task<string?>? _pointerLookup;

    /// <summary>Finds a file using Explorer's visible item and Shell path, without changing the selection.</summary>
    public static async Task<string?> FromPointerAsync(Win32.POINT point)
    {
        if (_pointerLookup is { IsCompleted: false }) return null;
        var lookup = Task.Run(() => ReadPathUnderPointerAsync(point));
        _pointerLookup = lookup;
        try { return await lookup.WaitAsync(TimeSpan.FromMilliseconds(750)); }
        catch (TimeoutException) { return null; } // Let a busy Explorer recover without queuing more automation calls.
    }

    private static async Task<string?> ReadPathUnderPointerAsync(Win32.POINT point)
    {
        try
        {
            if (GetFolderView(Win32.WindowFromPoint(point)) is not { } hit || ReadItemNameAt(point, hit.ProcessId) is not { } name)
                return null;

            string? path = await ReadOnShellThread(() =>
            {
                if (GetFolderView(Win32.WindowFromPoint(point)) != hit) return null;
                dynamic? view = FindShellView(hit.Window, hit.WindowClass, hit.Tab, requireExactTab: true, out _);
                if (view is null) return null;
                dynamic folder = view.Document.Folder;
                string? folderPath = folder.Self.Path;
                string? resolved = FindUniqueItem(folder.Items(), name);
                return (string?)view.Document.Folder.Self.Path == folderPath ? resolved : null;
            }).ConfigureAwait(false);

            // Ignore results if the view changed while its items were being queried.
            if (path is null || !Path.IsPathFullyQualified(path) || !File.Exists(path)) return null;
            bool sameItem = await Task.Run(() => GetFolderView(Win32.WindowFromPoint(point)) == hit &&
                ReadItemNameAt(point, hit.ProcessId) == name).ConfigureAwait(false);
            return sameItem ? path : null;
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"File under pointer: {ex.Message}");
            return null;
        }
    }

    private static FolderViewLocation? GetFolderView(IntPtr view)
    {
        const uint parent = 1, root = 2;
        while (view != IntPtr.Zero && ClassOf(view) != "SHELLDLL_DefView")
            view = GetAncestor(view, parent);
        if (view == IntPtr.Zero) return null;

        IntPtr window = GetAncestor(view, root);
        string cls = ClassOf(window);
        if (cls is not ("CabinetWClass" or "Progman" or "WorkerW") ||
            !string.Equals(Win32.ProcessNameOf(window), "explorer", StringComparison.OrdinalIgnoreCase))
            return null;

        IntPtr tab = GetAncestor(view, parent);
        while (tab != IntPtr.Zero && tab != window && ClassOf(tab) != "ShellTabWindowClass")
            tab = GetAncestor(tab, parent);
        Win32.GetWindowThreadProcessId(view, out uint processId);
        return new(window, view, tab == window ? IntPtr.Zero : tab, processId, cls);
    }

    private static string? ReadItemNameAt(Win32.POINT point, uint processId)
    {
        Point screen = new(point.X, point.Y);
        return ReadItemName(AutomationElement.FromPoint(screen), screen, processId);
    }

    private static string? ReadItemName(AutomationElement? element, Point screen, uint processId)
    {
        var walker = TreeWalker.RawViewWalker;
        for (; element is not null; element = walker.GetParent(element))
        {
            var current = element.Current;
            if (current.ProcessId != processId) return null;
            if (current.ControlType == ControlType.ListItem || current.ControlType == ControlType.DataItem)
                return !current.IsOffscreen && current.BoundingRectangle.Contains(screen) && !string.IsNullOrWhiteSpace(current.Name)
                    ? current.Name
                    : null;
            if (current.ControlType == ControlType.Pane || current.ControlType == ControlType.Window ||
                current.ControlType == ControlType.List || current.ControlType == ControlType.DataGrid)
                return null;
        }
        return null;
    }

    private static string? FindUniqueItem(object items, string name)
    {
        string? path = null;
        foreach (dynamic item in (dynamic)items)
        {
            if (!string.Equals((string?)item.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            string? candidate = item.Path;
            // Hidden extensions can give distinct items the same visible name. Do not guess.
            if (string.IsNullOrEmpty(candidate) || (path is not null && !string.Equals(path, candidate, StringComparison.Ordinal)))
                return null;
            path = candidate;
        }
        return path;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
}
