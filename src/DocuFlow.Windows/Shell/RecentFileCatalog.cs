using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace DocuFlow.Windows.Shell;

public enum RecentFileSource { Windows, Downloads, DocuFlow, Saved }

public sealed record RecentFile(string Path, DateTime ActivityUtc, RecentFileSource Source)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public bool OpenInExplorer => RecentFileCatalog.IsLauncher(Path);
}

public static class RecentFileCatalog
{
    private const int Limit = 8;
    private const int SubfoldersPerLocation = 16;
    private const FileAttributes DirectorySkip = FileAttributes.Hidden | FileAttributes.System |
        FileAttributes.ReparsePoint | FileAttributes.Offline;
    private static readonly HashSet<string> IncompleteExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".crdownload", ".part", ".partial", ".download", ".opdownload", ".tmp", ".filepart", ".!ut",
    };
    private static readonly HashSet<string> LauncherExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta",
        ".lnk", ".url", ".website", ".msi", ".msp", ".msix", ".msixbundle", ".appx", ".appxbundle", ".appinstaller",
        ".scr", ".cpl", ".reg", ".pif", ".scf", ".application", ".msc", ".shb", ".shs", ".diagcab",
    };

    public static bool WindowsHistoryEnabled
    {
        get
        {
            const string personalization = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
            const uint noRecentHistory = 0x40000002, noRecentMenu = 0x40000003;
            try
            {
                using var start = Registry.CurrentUser.OpenSubKey(personalization);
                return start?.GetValue("Start_TrackDocs") is not 0 && SHRestricted(noRecentHistory) == 0 && SHRestricted(noRecentMenu) == 0;
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException) { return false; }
        }
    }

    public static IReadOnlyList<RecentFile> Read(string? recentFolder, string? downloadsFolder,
        IReadOnlyList<RecentFile> outputFiles, CancellationToken token, IReadOnlyList<string>? savedFolders = null)
    {
        var best = new List<RecentFile>(Limit);
        foreach (var file in outputFiles)
        {
            token.ThrowIfCancellationRequested();
            if (IsAvailable(file.Path)) Offer(file);
        }

        ReadFolder(recentFolder, "*.lnk", link =>
        {
            DateTime time = link.LastWriteTimeUtc;
            if ((link.Attributes & FileAttributes.ReparsePoint) != 0 || (best.Count == Limit && time < best[^1].ActivityUtc)) return;
            if (ShortcutTarget(link.FullName) is { } path && IsAvailable(path))
                Offer(new RecentFile(path, time, RecentFileSource.Windows));
        }, token);
        ReadLocation(downloadsFolder, RecentFileSource.Downloads, includeSubfolders: savedFolders is not null);
        if (savedFolders is not null)
        {
            foreach (var folder in savedFolders.Distinct(StringComparer.OrdinalIgnoreCase))
                ReadLocation(folder, RecentFileSource.Saved, includeSubfolders: true);
        }
        return best;

        void ReadLocation(string? path, RecentFileSource source, bool includeSubfolders)
        {
            void Visit(FileInfo file)
            {
                DateTime time = file.CreationTimeUtc > file.LastWriteTimeUtc ? file.CreationTimeUtc : file.LastWriteTimeUtc;
                if (best.Count == Limit && time < best[^1].ActivityUtc) return;
                if (IsAvailable(file)) Offer(new RecentFile(file.FullName, time, source));
            }
            ReadFolder(path, "*", Visit, token);
            if (!includeSubfolders || path is null || !IsLocalPath(path)) return;
            try
            {
                var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = DirectorySkip };
                var folders = new List<DirectoryInfo>(SubfoldersPerLocation + 1);
                foreach (var folder in new DirectoryInfo(path).EnumerateDirectories("*", options))
                {
                    token.ThrowIfCancellationRequested();
                    if (folder.Name.StartsWith('.')) continue;
                    int index = folders.FindIndex(item => folder.LastWriteTimeUtc > item.LastWriteTimeUtc);
                    if (index >= 0) folders.Insert(index, folder);
                    else if (folders.Count < SubfoldersPerLocation) folders.Add(folder);
                    if (folders.Count > SubfoldersPerLocation) folders.RemoveAt(SubfoldersPerLocation);
                }
                foreach (var folder in folders) ReadFolder(folder.FullName, "*", Visit, token);
            }
            catch (Exception ex) when (IsFileException(ex)) { }
        }

        void Offer(RecentFile file)
        {
            int duplicate = best.FindIndex(item => string.Equals(item.Path, file.Path, StringComparison.OrdinalIgnoreCase));
            if (duplicate >= 0)
            {
                if (best[duplicate].ActivityUtc >= file.ActivityUtc) return;
                best.RemoveAt(duplicate);
            }
            int index = best.FindIndex(item => file.ActivityUtc > item.ActivityUtc ||
                (file.ActivityUtc == item.ActivityUtc && StringComparer.OrdinalIgnoreCase.Compare(file.Path, item.Path) < 0));
            if (index >= 0) best.Insert(index, file);
            else if (best.Count < Limit) best.Add(file);
            if (best.Count > Limit) best.RemoveAt(Limit);
        }
    }

    internal static bool IsLauncher(string path) => LauncherExtensions.Contains(Path.GetExtension(path));

    public static bool IsAvailable(string path)
    {
        try { return IsLocalPath(path) && IsAvailable(new FileInfo(path)); }
        catch (Exception ex) when (IsFileException(ex)) { return false; }
    }

    private static bool IsAvailable(FileInfo file)
    {
        const FileAttributes recallOnOpen = (FileAttributes)0x00040000, recallOnDataAccess = (FileAttributes)0x00400000;
        const FileAttributes unavailable = FileAttributes.Hidden | FileAttributes.System | FileAttributes.Directory |
            FileAttributes.Offline | FileAttributes.Temporary | recallOnOpen | recallOnDataAccess;
        var attributes = file.Attributes;
        return (attributes & unavailable) == 0 && ((attributes & FileAttributes.ReparsePoint) == 0 || file.LinkTarget is null) &&
               !file.Name.StartsWith("~$", StringComparison.Ordinal) &&
               !IncompleteExtensions.Contains(file.Extension) && file.Exists;
    }

    internal static IReadOnlyList<string> FindRecentDocuments(string caption, CancellationToken token)
    {
        if (!WindowsHistoryEnabled) return [];
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Recent), "*.lnk", link =>
        {
            if ((link.Attributes & FileAttributes.ReparsePoint) != 0) return;
            string name = Path.GetFileNameWithoutExtension(link.Name);
            // Windows can suffix the shortcut name when two files share a name.
            int suffix = name.LastIndexOf(" (", StringComparison.Ordinal);
            if (suffix >= 0 && name.EndsWith(')') && int.TryParse(name.AsSpan(suffix + 2, name.Length - suffix - 3), out _))
                name = name[..suffix];
            if ((CaptionStartsWith(caption, name) || caption.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase) ||
                 CaptionStartsWith(caption, Path.GetFileNameWithoutExtension(name))) &&
                ShortcutTarget(link.FullName) is { } path && MatchesDocument(caption, path))
                matches.Add(path);
        }, token);
        return matches.ToArray();
    }

    internal static bool MatchesDocument(string caption, string path) =>
        CaptionStartsWith(caption, Path.GetFileName(path)) || CaptionStartsWith(caption, Path.GetFileNameWithoutExtension(path));

    private static bool CaptionStartsWith(string caption, string name) =>
        name.Length != 0 && (caption.Equals(name, StringComparison.OrdinalIgnoreCase) ||
            caption.StartsWith(name + " - ", StringComparison.OrdinalIgnoreCase) ||
            caption.StartsWith(name + " – ", StringComparison.OrdinalIgnoreCase) ||
            caption.StartsWith(name + " — ", StringComparison.OrdinalIgnoreCase));

    private static void ReadFolder(string? path, string pattern, Action<FileInfo> visit, CancellationToken token)
    {
        if (path is null || !IsLocalPath(path)) return;
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            foreach (var file in new DirectoryInfo(path).EnumerateFiles(pattern, options))
            {
                token.ThrowIfCancellationRequested();
                try { visit(file); }
                catch (Exception ex) when (IsFileException(ex) || ex is COMException) { }
            }
        }
        catch (Exception ex) when (IsFileException(ex)) { }
    }

    private static bool IsFileException(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;

    private static bool IsLocalPath(string path) => path is [var drive, ':', '\\' or '/', ..] && char.IsAsciiLetter(drive) &&
        GetDriveType(path[..2] + "\\") is 2 or 3 or 5 or 6;

    private static string? ShortcutTarget(string shortcutPath)
    {
        var shellLink = new ShellLink();
        try
        {
            ((IPersistFile)shellLink).Load(shortcutPath, 0); // read only, without resolving or launching the shortcut
            var file = new StringBuilder(32768);
            const uint rawPath = 4;
            var link = (IShellLinkW)shellLink;
            if (link.GetPath(file, file.Capacity, IntPtr.Zero, rawPath) != 0 || file.Length == 0) return null;
            string path = Environment.ExpandEnvironmentVariables(file.ToString());
            return IsLocalPath(path) ? Path.GetFullPath(path) : null;
        }
        finally { Marshal.ReleaseComObject(shellLink); }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr findData, uint flags);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetDriveType(string root);

    [DllImport("shell32.dll")]
    private static extern uint SHRestricted(uint restriction);
}
