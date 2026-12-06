using System.Runtime.InteropServices;
using System.Windows.Threading;
using DocuFlow.Windows.Interop;
using Microsoft.CSharp.RuntimeBinder;

namespace DocuFlow.Windows.Shell;

/// <summary>Session-only history of actual window closures and File Explorer tabs.</summary>
public sealed class ClosedWindowHistory : IDisposable
{
    private const uint Foreground = 3, Destroy = 0x8001, NameChange = 0x800C;
    private const int Limit = 8, MaxObserved = 192;
    private readonly DispatcherTimer _timer;
    private readonly Win32.WinEventProc _callback;
    private readonly IntPtr[] _hooks;
    private readonly Dictionary<IntPtr, Observation> _windows = [];
    private readonly Dictionary<IntPtr, (IntPtr Parent, ClosedTarget Target)> _folders = [];
    private readonly List<ClosedTarget> _history = [];
    private readonly CancellationTokenSource _lifetime = new();
    private bool _reading, _disposed;

    private sealed class Observation(ClosedWindow window)
    {
        public ClosedWindow Window = window;
        public ClosedTarget? App, Document;
        public bool Dirty = true;
        public long LastRead;
    }

    public ClosedWindowHistory(Dispatcher dispatcher)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(110) };
        _timer.Tick += OnTick;
        _callback = OnEvent;
        _hooks = [Hook(Foreground), Hook(Destroy, Win32.EVENT_OBJECT_SHOW), Hook(NameChange)];
        if (!IsAvailable) { Dispose(); return; }
        EnumWindows((handle, parameter) => { Observe(handle); return true; }, IntPtr.Zero);
        _timer.Start();
    }

    public bool IsAvailable => !_disposed && _hooks.All(hook => hook != IntPtr.Zero);

    public IReadOnlyList<ClosedTarget> Items => _history.ToArray();

    public void Clear() => _history.Clear();

    public void Remove(ClosedTarget item) => _history.Remove(item);

    private IntPtr Hook(uint first, uint? last = null) => Win32.SetWinEventHook(first, last ?? first, IntPtr.Zero, _callback,
        0, 0, Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);

    private void OnEvent(IntPtr hook, uint kind, IntPtr window, int objectId, int child, uint thread, uint time)
    {
        if (_disposed || window == IntPtr.Zero || objectId != Win32.OBJID_WINDOW || child != 0) return;
        if (kind == Destroy)
        {
            Close(window, thread);
            return;
        }
        if (kind == Foreground || kind == Win32.EVENT_OBJECT_SHOW || _windows.ContainsKey(window) || window == GetForegroundWindow())
            Observe(window);
    }

    private void Observe(IntPtr handle)
    {
        if (ClosedWindowTargets.ReadWindow(handle) is not { } window) return;
        if (!_windows.TryGetValue(handle, out var state) ||
            state.Window.ProcessId != window.ProcessId || state.Window.ThreadId != window.ThreadId)
        {
            if (_windows.Count >= MaxObserved) Forget(_windows.First().Key);
            Forget(handle);
            var observation = new Observation(window);
            // Keep a launch target as soon as a window is observed. A quick close can beat the background document lookup.
            if (window.ClassName != "CabinetWClass" && ClosedWindowTargets.ReadAppIdentity(handle, window.ProcessId, window.ClassName) is { } identity)
                observation.App = ClosedWindowTargets.AppTarget(identity);
            _windows.Add(handle, observation);
            return;
        }
        if (state.Window == window) return;
        state.Window = window;
        // A caption change can mean a different file. Keep the app as the fallback until resolved.
        state.Document = null;
        state.Dirty = true;
    }

    private void Close(IntPtr handle, uint thread)
    {
        if (_folders.TryGetValue(handle, out var folder) && _windows.TryGetValue(folder.Parent, out var owner) &&
            owner.Window.ThreadId == thread)
        {
            _folders.Remove(handle);
            Remember(folder.Target);
        }
        if (!_windows.TryGetValue(handle, out var state) || state.Window.ThreadId != thread) return;
        if ((state.Document ?? state.App) is { } target) Remember(target);
        foreach (var tab in _folders.Values.Where(item => item.Parent == handle).ToArray()) Remember(tab.Target);
        Forget(handle);
    }

    private void Forget(IntPtr handle)
    {
        _windows.Remove(handle);
        foreach (var key in _folders.Where(pair => pair.Value.Parent == handle).Select(pair => pair.Key).ToArray())
            _folders.Remove(key);
    }

    private void Remember(ClosedTarget target)
    {
        _history.RemoveAll(previous => previous.Kind == target.Kind && previous.Target.Equals(target.Target, StringComparison.OrdinalIgnoreCase));
        _history.Insert(0, target with { ClosedAt = DateTimeOffset.UtcNow });
        if (_history.Count > Limit) _history.RemoveAt(Limit);
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_disposed || _reading) return;
        var foreground = GetForegroundWindow();
        long now = Environment.TickCount64;
        var pending = _windows.Values.Where(state => state.Dirty ||
            (state.Window.ClassName == "CabinetWClass" && state.Window.Handle == foreground && now - state.LastRead >= 700))
            .OrderByDescending(state => state.Window.Handle == foreground).Take(12)
            .Select(state => (State: state, Window: state.Window)).ToArray();
        if (pending.Length == 0) return;
        var token = _lifetime.Token;
        _reading = true;
        try
        {
            var results = await ExplorerSelection.ReadClosedTargetsAsync(() =>
                pending.Select(item => ReadTarget(item.Window, token)).ToArray());
            if (_disposed) return;
            for (int i = 0; i < results.Length; i++)
            {
                var (state, window) = pending[i];
                if (!_windows.TryGetValue(window.Handle, out var current) || current != state || state.Window != window) continue;
                state.Dirty = false;
                state.LastRead = now;
                state.App = results[i].App ?? state.App;
                state.Document = results[i].Document;
                foreach (var (tab, folder) in results[i].Folders)
                    _folders[tab] = (window.Handle, folder);
                // Forget folders replaced by non-file views. A vanished tab's destroy event may still be in the queue.
                foreach (var tab in _folders.Where(pair => pair.Value.Parent == window.Handle &&
                    results[i].Folders.All(item => item.Tab != pair.Key) && IsWindow(pair.Key)).Select(pair => pair.Key).ToArray())
                    _folders.Remove(tab);
            }
        }
        catch (OperationCanceledException) when (_disposed) { }
        finally { _reading = false; }
    }

    private static (ClosedTarget? App, ClosedTarget? Document, IReadOnlyList<(IntPtr Tab, ClosedTarget Folder)> Folders) ReadTarget(
        ClosedWindow window, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (Win32.GetWindowThreadProcessId(window.Handle, out uint processId) != window.ThreadId || processId != window.ProcessId)
                return (null, null, []);
            if (window.ClassName == "CabinetWClass")
                return (null, null, ExplorerSelection.ReadClosedExplorerFolders(window.Handle));
            var (app, document) = ClosedWindowTargets.ResolveApp(window, token);
            return (app, document, []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or COMException or RuntimeBinderException)
        {
            return (null, null, []);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _lifetime.Cancel();
        _lifetime.Dispose();
        foreach (var hook in _hooks)
            if (hook != IntPtr.Zero) Win32.UnhookWinEvent(hook);
        _windows.Clear();
        _folders.Clear();
        _history.Clear();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    private delegate bool EnumWindowCallback(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);
}
