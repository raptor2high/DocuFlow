using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows.Threading;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

public readonly record struct AppWindowIdentity(string Executable, string? PackageId);

/// <summary>Reads executable and package identities from Windows, without relying on window titles.</summary>
public sealed class ForegroundApps : IDisposable
{
    private readonly Win32.WinEventProc _callback;
    private readonly IntPtr _hook;
    private readonly DispatcherTimer _monitor;
    private IntPtr _lastWindow;
    private uint _lastProcess;
    private AppWindowIdentity? _lastIdentity;
    private bool _disposed;

    public ForegroundApps(Action changed)
    {
        _callback = (_, _, _, _, _, _, _) =>
        {
            if (_disposed) return;
            _lastWindow = IntPtr.Zero;
            changed();
        };
        _hook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _callback, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        // Some hosted windows come to the foreground before their app process is attached.
        _monitor = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(200) };
        _monitor.Tick += (_, _) =>
        {
            if (_lastIdentity is null) _lastWindow = IntPtr.Zero;
            changed();
        };
        _monitor.Start();
    }

    public AppWindowIdentity? Current()
    {
        var window = VsCodeSelection.ForegroundWindow;
        if (window == IntPtr.Zero || Win32.GetWindowThreadProcessId(window, out uint process) == 0 ||
            process == Environment.ProcessId) return null;
        if (window != _lastWindow || process != _lastProcess)
        {
            _lastWindow = window;
            _lastProcess = process;
            _lastIdentity = ClosedWindowTargets.ReadAppIdentity(window, process, Win32.ClassNameOf(window));
        }
        return _lastIdentity;
    }

    public static IReadOnlyList<AppWindowIdentity> OpenWindows()
    {
        var apps = new Dictionary<string, AppWindowIdentity>(StringComparer.OrdinalIgnoreCase);
        EnumWindows((handle, _) =>
        {
            if (ClosedWindowTargets.ReadWindow(handle) is { } window &&
                ClosedWindowTargets.ReadAppIdentity(window.Handle, window.ProcessId, window.ClassName) is { } app &&
                string.Equals(Path.GetExtension(app.Executable), ".exe", StringComparison.OrdinalIgnoreCase))
                apps.TryAdd(app.PackageId ?? app.Executable, app);
            return true;
        }, IntPtr.Zero);
        return apps.Values.ToArray();
    }

    public static IReadOnlyList<AppWindowIdentity> ClosableApps() => ClosableWindows()
        .Select(item => item.App)
        .DistinctBy(app => app.PackageId ?? app.Executable, StringComparer.OrdinalIgnoreCase).ToArray();

    public static async Task<IReadOnlyList<string>> CloseAppWindowsAsync(IReadOnlyList<string> targets, CancellationToken token)
    {
        var remaining = new List<(IntPtr Handle, uint Process, string Target)>();
        var failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (window, app) in ClosableWindows())
        {
            token.ThrowIfCancellationRequested();
            string identity = app.PackageId ?? app.Executable;
            var target = targets.FirstOrDefault(value => value.Equals(identity, StringComparison.OrdinalIgnoreCase));
            if (target is null || Win32.GetWindowThreadProcessId(window.Handle, out uint process) == 0 ||
                process != window.ProcessId || ClosedWindowTargets.ReadAppIdentity(window.Handle, process, window.ClassName) != app) continue;
            if (PostMessage(window.Handle, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero))
                remaining.Add((window.Handle, process, target));
            else failed.Add(target);
        }

        var wait = Stopwatch.StartNew();
        while (remaining.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            remaining.RemoveAll(item => Win32.GetWindowThreadProcessId(item.Handle, out uint process) == 0 ||
                process != item.Process || !IsWindowVisible(item.Handle));
            if (remaining.Count == 0 || wait.ElapsedMilliseconds >= 1500) break;
            await Task.Delay(75, token).ConfigureAwait(false);
        }
        return [.. failed.Union(remaining.Select(item => item.Target), StringComparer.OrdinalIgnoreCase)];
    }

    private static List<(ClosedWindow Window, AppWindowIdentity App)> ClosableWindows()
    {
        var windows = new List<(ClosedWindow, AppWindowIdentity)>();
        EnumWindows((handle, _) =>
        {
            if (ClosedWindowTargets.ReadWindow(handle) is { } window &&
                ClosedWindowTargets.ReadAppIdentity(handle, window.ProcessId, window.ClassName) is { } app &&
                ClosedWindowTargets.AppTarget(app) is not null)
                windows.Add((window, app));
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _monitor.Stop();
        if (_hook != IntPtr.Zero) Win32.UnhookWinEvent(_hook);
        GC.KeepAlive(_callback);
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
}
