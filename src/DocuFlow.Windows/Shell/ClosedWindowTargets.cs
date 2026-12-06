using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DocuFlow.Windows.Interop;
using Microsoft.Win32.SafeHandles;

namespace DocuFlow.Windows.Shell;

public enum ClosedTargetKind { Folder, Document, App, PackagedApp }
public enum ClosedTargetResult { Opened, Missing, Failed }

public sealed record ClosedTarget(ClosedTargetKind Kind, string Target, string Name, string Detail)
{
    public string? IconPath { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
}

internal readonly record struct ClosedWindow(IntPtr Handle, uint ProcessId, uint ThreadId, string ClassName, string Caption);

public static class ClosedWindowTargets
{
    private const int MaxCaption = 1024;
    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".rtf", ".pdf", ".doc", ".docx", ".odt", ".xls", ".xlsx", ".ods", ".csv",
        ".ppt", ".pptx", ".odp", ".one", ".log", ".json", ".xml", ".jpg", ".jpeg", ".png", ".gif", ".webp",
        ".bmp", ".tiff", ".heic", ".svg", ".mp3", ".flac", ".wav", ".m4a", ".mp4", ".mkv", ".mov", ".webm",
    };
    private static readonly HashSet<string> AppHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost",
        "SearchHost", "SearchApp", "LockApp", "TextInputHost", "RuntimeBroker", "dwm", "conhost", "OpenConsole",
        "cmd", "powershell", "pwsh", "wscript", "cscript", "rundll32", "regsvr32", "msiexec", "dllhost", "mmc",
    };

    internal static ClosedWindow? ReadWindow(IntPtr window)
    {
        const uint root = 2, owner = 4, cloaked = 14;
        if (window == IntPtr.Zero || GetAncestor(window, root) != window || !IsWindowVisible(window) ||
            GetWindow(window, owner) != IntPtr.Zero ||
            (Win32.GetWindowLongPtr(window, Win32.GWL_EXSTYLE).ToInt64() & (Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE)) != 0)
            return null;
        uint thread = Win32.GetWindowThreadProcessId(window, out uint process);
        if (thread == 0 || process == Environment.ProcessId ||
            (DwmGetWindowAttribute(window, cloaked, out int hidden, sizeof(int)) == 0 && hidden != 0)) return null;
        string cls = Win32.ClassNameOf(window);
        if (cls is "" or "#32770" or "Progman" or "WorkerW" or "Shell_TrayWnd") return null;
        var title = new StringBuilder(MaxCaption);
        if (GetWindowText(window, title, title.Capacity) <= 0) return null;
        return new ClosedWindow(window, process, thread, cls, title.ToString());
    }

    internal static (ClosedTarget? App, ClosedTarget? Document) ResolveApp(ClosedWindow window, CancellationToken token)
    {
        if (ReadAppIdentity(window.Handle, window.ProcessId, window.ClassName) is not { } identity) return (null, null);
        var (executable, appId) = identity;
        var app = AppTarget(identity);
        if (app is null) return (null, null);

        try
        {
            if (FileVersionInfo.GetVersionInfo(executable).FileDescription?.Trim() is { Length: > 0 } description &&
                !description.Equals(Path.GetFileName(executable), StringComparison.OrdinalIgnoreCase))
                app = app with { Name = description };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception) { }
        if (!RecentFileCatalog.WindowsHistoryEnabled) return (app, null);

        string caption = window.Caption.TrimStart('*', ' ');
        string[] matches = RecentFileCatalog.FindRecentDocuments(caption, token)
            .Where(path => DocumentExtensions.Contains(Path.GetExtension(path)) && RecentFileCatalog.IsAvailable(path) &&
                IsDocumentHandler(path, executable, appId))
            .Take(2).ToArray();
        var document = matches.Length == 1
            ? new ClosedTarget(ClosedTargetKind.Document, matches[0], Path.GetFileName(matches[0]), Path.GetDirectoryName(matches[0]) ?? "")
            : null;
        return (app, document);
    }

    internal static ClosedTarget? AppTarget(AppWindowIdentity identity)
    {
        var (executable, appId) = identity;
        string name = Path.GetFileNameWithoutExtension(executable);
        if (AppHosts.Contains(name) || !IsDrivePath(executable) ||
            !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;

        return new ClosedTarget(appId is null ? ClosedTargetKind.App : ClosedTargetKind.PackagedApp,
            appId ?? executable, name, "App") { IconPath = executable };
    }

    internal static AppWindowIdentity? ReadAppIdentity(IntPtr window, uint ownerProcess, string windowClass)
    {
        uint processId = ownerProcess;
        if (windowClass == "ApplicationFrameWindow")
        {
            EnumChildWindows(window, (child, _) =>
            {
                if (Win32.ClassNameOf(child) != "Windows.UI.Core.CoreWindow") return true;
                Win32.GetWindowThreadProcessId(child, out uint owner);
                if (owner == 0 || owner == ownerProcess) return true;
                processId = owner;
                return false;
            }, IntPtr.Zero);
            if (processId == ownerProcess) return null;
        }

        using var process = OpenProcess(0x1000, false, processId); // PROCESS_QUERY_LIMITED_INFORMATION
        if (process.IsInvalid) return null;
        var image = new StringBuilder(32768);
        int length = image.Capacity;
        return QueryFullProcessImageName(process, 0, image, ref length) ? new(image.ToString(), ReadAppId(process)) : null;
    }

    private static bool IsDocumentHandler(string path, string executable, string? appId)
    {
        const uint executableProperty = 2, appIdProperty = 21;
        string extension = Path.GetExtension(path);
        string? handler = ReadAssociation(extension, executableProperty);
        if (string.Equals(handler, executable, StringComparison.OrdinalIgnoreCase)) return true;
        if (appId is null) return false;
        if (string.Equals(ReadAssociation(extension, appIdProperty), appId, StringComparison.OrdinalIgnoreCase)) return true;

        // The Windows Notepad association can point to its System32 compatibility launcher.
        string notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        return appId.StartsWith("Microsoft.WindowsNotepad_", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(handler, notepad, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadAssociation(string extension, uint property)
    {
        var value = new StringBuilder(1024);
        uint size = (uint)value.Capacity;
        return AssocQueryString(0, property, extension, "open", value, ref size) == 0 ? value.ToString() : null;
    }

    private static string? ReadAppId(SafeProcessHandle process)
    {
        var id = new StringBuilder(256);
        uint length = (uint)id.Capacity;
        return GetApplicationUserModelId(process, ref length, id) == 0 && IsPackagedId(id.ToString()) ? id.ToString() : null;
    }

    private static bool IsPackagedId(string id)
    {
        int separator = id.IndexOf('!');
        return separator > 0 && separator < id.Length - 1 &&
            id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '!') && id.LastIndexOf('!') == separator;
    }

    internal static bool IsDrivePath(string? path) => path is [var drive, ':', '\\' or '/', ..] && char.IsAsciiLetter(drive);

    public static ClosedTargetResult Open(ClosedTarget item)
    {
        try
        {
            if (item.Kind == ClosedTargetKind.PackagedApp)
                return IsPackagedId(item.Target) ? ActivatePackage(item.Target) : ClosedTargetResult.Missing;
            if (!IsDrivePath(item.Target)) return ClosedTargetResult.Missing;
            if (item.Kind == ClosedTargetKind.Folder ? !Directory.Exists(item.Target) :
                item.Kind == ClosedTargetKind.Document
                    ? !DocumentExtensions.Contains(Path.GetExtension(item.Target)) || !RecentFileCatalog.IsAvailable(item.Target)
                    : !File.Exists(item.Target) || !Path.GetExtension(item.Target).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                return ClosedTargetResult.Missing;
            bool app = item.Kind == ClosedTargetKind.App;
            using var started = Process.Start(new ProcessStartInfo(item.Target)
            {
                UseShellExecute = !app,
                Verb = app ? "" : "open",
                WorkingDirectory = app ? Path.GetDirectoryName(item.Target) ?? "" : "",
            });
            return ClosedTargetResult.Opened;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 3 or 1168) { return ClosedTargetResult.Missing; }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException or COMException)
        {
            return ClosedTargetResult.Failed;
        }
    }

    private static ClosedTargetResult ActivatePackage(string id)
    {
        object manager = new ActivationManager();
        try
        {
            int result = ((IApplicationActivationManager)manager).ActivateApplication(id, null, 0, out _);
            return result >= 0 ? ClosedTargetResult.Opened :
                (uint)result is 0x80070490 or 0x80070002 or 0x80040154 ? ClosedTargetResult.Missing : ClosedTargetResult.Failed;
        }
        finally { Marshal.ReleaseComObject(manager); }
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    private class ActivationManager { }

    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments, uint options, out uint processId);
    }

    private delegate bool ChildWindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, ChildWindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out int value, int size);
    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int length);
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(SafeProcessHandle process, ref uint length, StringBuilder id);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int AssocQueryString(uint flags, uint property, string association, string verb, StringBuilder value, ref uint size);
}
