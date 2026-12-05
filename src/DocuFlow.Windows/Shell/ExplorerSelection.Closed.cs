using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.CSharp.RuntimeBinder;

namespace DocuFlow.Windows.Shell;

public static partial class ExplorerSelection
{
    internal static Task<T> ReadClosedTargetsAsync<T>(Func<T> read) =>
        ShellLookupDispatcher.Value.InvokeAsync(read, DispatcherPriority.Background).Task;

    internal static IReadOnlyList<(IntPtr Tab, ClosedTarget Folder)> ReadClosedExplorerFolders(IntPtr window)
    {
        var folders = new List<(IntPtr, ClosedTarget)>();
        object? shell = null, views = null;
        try
        {
            if (Type.GetTypeFromProgID("Shell.Application") is not { } type) return folders;
            shell = Activator.CreateInstance(type);
            if (shell is null) return folders;
            views = ((dynamic)shell).Windows();
            if (views is null) return folders;
            int count = ((dynamic)views).Count;
            for (int i = 0; i < count; i++)
            {
                object? view = null, document = null, folder = null, item = null;
                try
                {
                    view = ((dynamic)views).Item(i);
                    if (view is null || new IntPtr((long)((dynamic)view).HWND) != window) continue;
                    document = ((dynamic)view).Document;
                    folder = ((dynamic)document!).Folder;
                    item = ((dynamic)folder!).Self;
                    string? path = ((dynamic)item!).Path;
                    if (path is null || !ClosedWindowTargets.IsDrivePath(path)) continue;
                    IntPtr tab = TabWindowOf(view);
                    string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
                    folders.Add((tab, new ClosedTarget(ClosedTargetKind.Folder, path, name.Length == 0 ? path : name, path)));
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException or ArgumentException) { }
                finally { Release(item); Release(folder); Release(document); Release(view); }
            }
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException) { }
        finally { Release(views); Release(shell); }
        // Legacy Explorer has one folder per window. A tab with an unknown HWND is otherwise ambiguous.
        if (folders.Count == 1 && folders[0].Item1 == IntPtr.Zero) folders[0] = (window, folders[0].Item2);
        return folders.Where(folder => folder.Item1 != IntPtr.Zero).ToArray();

        static void Release(object? item)
        {
            if (item is not null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
        }
    }
}
