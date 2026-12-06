using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;

namespace DocuFlow.Windows.Shell;

public sealed record RecycledItem(string Id, string OriginalPath, DateTime DeletedAt, bool IsFolder)
{
    public string Name => System.IO.Path.GetFileName(OriginalPath);
    public string OriginalFolder => System.IO.Path.GetDirectoryName(OriginalPath) ?? "";
}

public enum RecycleRestore { Restored, Missing, NameConflict, Unavailable }

/// <summary>Queries the current user's Windows Recycle Bin and delegates restoration to Windows.</summary>
public static class RecycleBinHistory
{
    private const int RecycleBinFolder = 10, Limit = 8;

    public static IReadOnlyList<RecycledItem> Read(CancellationToken token) => VisitItems(items =>
    {
        var newest = new List<RecycledItem>(Limit);
        int count = items.Count;
        for (int index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            object? item = null;
            try
            {
                item = items.Item(index);
                if (item is null) continue;
                if (Describe(item) is not { } entry) continue;
                int position = newest.FindIndex(saved => saved.DeletedAt < entry.DeletedAt ||
                    (saved.DeletedAt == entry.DeletedAt && StringComparer.Ordinal.Compare(saved.Id, entry.Id) > 0));
                if (position >= 0) newest.Insert(position, entry);
                else if (newest.Count < Limit) newest.Add(entry);
                if (newest.Count > Limit) newest.RemoveAt(Limit);
            }
            catch (Exception ex) when (ex is COMException or ArgumentException or RuntimeBinderException) { }
            finally { Release(item); }
        }
        return newest;
    });

    public static RecycleRestore Restore(RecycledItem entry, CancellationToken token) => VisitItems(items =>
    {
        token.ThrowIfCancellationRequested();
        if (!IsDrivePath(entry.Id) || !Exists(entry.Id)) return RecycleRestore.Missing;
        int count = items.Count;
        for (int index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            object? item = items.Item(index);
            if (item is null) continue;
            try
            {
                var shellItem = (dynamic)item;
                if (!string.Equals((string?)shellItem.Path, entry.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (Describe(item) is not { } current || current != entry || !Exists(entry.Id)) return RecycleRestore.Missing;
                if (Exists(entry.OriginalPath)) return RecycleRestore.NameConflict;
                token.ThrowIfCancellationRequested();
                // Use the same Restore action as Explorer, including Windows' own conflict handling.
                shellItem.InvokeVerb("undelete");
                for (int poll = 0; poll < 60; poll++)
                {
                    if (!Exists(entry.Id))
                        return Exists(entry.OriginalPath) ? RecycleRestore.Restored : RecycleRestore.Missing;
                    Thread.Sleep(100);
                }
                return Exists(entry.OriginalPath) ? RecycleRestore.NameConflict : RecycleRestore.Unavailable;
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or RuntimeBinderException)
            {
                return RecycleRestore.Unavailable;
            }
            finally { Release(item); }
        }
        return RecycleRestore.Missing;
    });

    private static RecycledItem? Describe(dynamic item)
    {
        string? id = item.Path;
        string? name = item.ExtendedProperty("System.FileName") as string;
        string? folder = item.ExtendedProperty("System.Recycle.DeletedFrom") as string;
        if (!IsDrivePath(id) || !IsDrivePath(folder) || string.IsNullOrWhiteSpace(name) || name is "." or ".." ||
            name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ||
            item.ExtendedProperty("System.Recycle.DateDeleted") is not DateTime deleted) return null;
        return new RecycledItem(id!, System.IO.Path.Combine(folder!, name), deleted, (bool)item.IsFolder);
    }

    private static bool IsDrivePath(string? path) => path is [var drive, ':', '\\', ..] && char.IsAsciiLetter(drive);

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    private static T VisitItems<T>(Func<dynamic, T> visit)
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Windows Shell is unavailable.");
        object? shell = null, bin = null, items = null;
        try
        {
            shell = Activator.CreateInstance(shellType) ?? throw new InvalidOperationException("Windows Shell is unavailable.");
            bin = ((dynamic)shell).NameSpace(RecycleBinFolder) ?? throw new InvalidOperationException("The Recycle Bin is unavailable.");
            items = ((dynamic)bin).Items() ?? throw new InvalidOperationException("The Recycle Bin is unavailable.");
            return visit(items);
        }
        finally
        {
            Release(items);
            Release(bin);
            Release(shell);
        }
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
