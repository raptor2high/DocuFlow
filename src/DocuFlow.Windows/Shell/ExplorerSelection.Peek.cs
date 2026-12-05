using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using DocuFlow.Windows.Interop;
using Microsoft.CSharp.RuntimeBinder;

namespace DocuFlow.Windows.Shell;

public sealed record PeekItem(string Name, string Path, bool Folder)
{
    public string DisplayName { get; init; } = Name;

    public bool IsKnownSystemItem => Path.ToUpperInvariant() is "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}" or
        "::{645FF040-5081-101B-9F08-00AA002F954E}" or "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}";
}

public static partial class ExplorerSelection
{
    private static Task<Win32.POINT?>? _peekOriginLookup;

    internal static ExplorerPeekShortcut.Request? GetPeekFocus()
    {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        const uint menuOrMove = 0x1e;
        if (!GetGUIThreadInfo(0, ref info) || (info.Flags & menuOrMove) != 0 || info.Caret != IntPtr.Zero ||
            ClassOf(info.Active) is not ("CabinetWClass" or "Progman" or "WorkerW") ||
            ClassOf(info.Focus) is not ("DirectUIHWND" or "SysListView32"))
            return null;
        return new(info.Active, info.Focus);
    }

    public static bool IsPeekFocusCurrent(ExplorerPeekShortcut.Request request) => GetPeekFocus() == request;

    public static async Task<IReadOnlyList<PeekItem>> ReadPeekItemsAsync(ExplorerPeekShortcut.Request request)
    {
        try
        {
            if (!IsPeekFocusCurrent(request) || GetFolderView(request.Focus) is not { } location ||
                location.Window != request.Window ||
                (location.WindowClass == "CabinetWClass" && !IsItemListFocused(location.ProcessId))) return [];
            return await ReadOnShellThread<IReadOnlyList<PeekItem>>(() =>
            {
                if (!IsPeekFocusCurrent(request)) return [];
                object? browser = null, document = null, selected = null;
                try
                {
                    browser = FindShellView(location.Window, location.WindowClass, location.Tab, requireExactTab: true, out _);
                    if (browser is null) return [];
                    document = ((dynamic)browser).Document;
                    selected = ((dynamic)document!).SelectedItems();
                    if (selected is null) return [];
                    var result = new List<PeekItem>();
                    int count = Math.Min((int)((dynamic)selected).Count, 100);
                    for (int i = 0; i < count; i++)
                    {
                        object? entry = ((dynamic)selected).Item(i);
                        try
                        {
                            if (entry is null) continue;
                            dynamic item = entry;
                            string? path = item.Path;
                            string? name = item.Name;
                            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(name)) continue;
                            bool folder = (bool)item.IsFolder;
                            string displayName = name;
                            if (!folder && Path.IsPathFullyQualified(path)) name = Path.GetFileName(path);
                            result.Add(new(name, path, folder) { DisplayName = displayName });
                        }
                        finally { ReleasePeekObject(entry); }
                    }
                    return IsPeekFocusCurrent(request) ? result : [];
                }
                finally { ReleasePeekObject(selected); ReleasePeekObject(document); ReleasePeekObject(browser); }
            }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException or InvalidOperationException or ArgumentException or
            System.Windows.Automation.ElementNotAvailableException)
        {
            return [];
        }
    }

    public static async Task<Win32.POINT?> FindPeekOriginAsync(ExplorerPeekShortcut.Request request, PeekItem item, bool singleSelection)
    {
        if (_peekOriginLookup is { IsCompleted: false }) return null;
        var lookup = Task.Run(() =>
        {
            if (!IsPeekFocusCurrent(request)) return null;
            var origin = ReadPeekOrigin(request.Focus, item, singleSelection);
            return IsPeekFocusCurrent(request) ? origin : null;
        });
        _peekOriginLookup = lookup;
        try { return await lookup.WaitAsync(TimeSpan.FromMilliseconds(120)).ConfigureAwait(false); }
        catch (TimeoutException) { return null; }
    }

    private static Win32.POINT? ReadPeekOrigin(IntPtr viewHandle, PeekItem item, bool singleSelection)
    {
        try
        {
            if (!Win32.GetWindowRect(viewHandle, out var viewBounds))
                return null;

            var view = AutomationElement.FromHandle(viewHandle);
            var focused = AutomationElement.FocusedElement;
            AutomationElement? selected = null;
            if (singleSelection && focused?.Current.ProcessId == view.Current.ProcessId &&
                focused.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object focusedPattern) &&
                ((SelectionItemPattern)focusedPattern).Current.IsSelected && Matches(focused, item))
            {
                selected = focused;
            }
            else
            {
                var list = view.TryGetCurrentPattern(SelectionPattern.Pattern, out _) ? view :
                    view.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsSelectionPatternAvailableProperty, true));
                if (list is null || !list.TryGetCurrentPattern(SelectionPattern.Pattern, out object pattern))
                    return null;
                var candidates = ((SelectionPattern)pattern).Current.GetSelection().Where(entry => Matches(entry, item)).Take(2).ToArray();
                if (candidates.Length == 1) selected = candidates[0];
            }

            if (selected is null || selected.Current.IsOffscreen) return null;
            var bounds = selected.Current.BoundingRectangle;
            if (bounds.IsEmpty || viewBounds.Width <= 0 || viewBounds.Height <= 0) return null;
            bounds.Intersect(new Rect(viewBounds.Left, viewBounds.Top, viewBounds.Width, viewBounds.Height));
            if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1) return null;

            // Details rows span the list. Use the file icon at the left of a wide row.
            double x = bounds.Width > bounds.Height * 3 ? bounds.Left + Math.Min(bounds.Height, 32) : bounds.Left + bounds.Width / 2;
            return new((int)Math.Round(x), (int)Math.Round(bounds.Top + bounds.Height / 2));
        }
        catch (Exception ex) when (ex is COMException or ElementNotAvailableException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static bool Matches(AutomationElement entry, PeekItem item)
    {
        var current = entry.Current;
        return (current.ControlType == ControlType.ListItem || current.ControlType == ControlType.DataItem) &&
               (string.Equals(current.Name, item.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(current.Name, item.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static void ReleasePeekObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
