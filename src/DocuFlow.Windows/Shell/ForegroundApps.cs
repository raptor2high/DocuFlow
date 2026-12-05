using System.Runtime.InteropServices;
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
}
