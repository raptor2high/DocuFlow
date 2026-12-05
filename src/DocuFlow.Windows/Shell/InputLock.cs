using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>Temporarily filters input on the interactive desktop. The hook thread owns the recovery paths.</summary>
public sealed class InputLock(uint modifiers, uint shortcut, bool lockMouse, TimeSpan? trial, Action released) : IDisposable
{
    private const int Escape = 0x1b, Delete = 0x2e, DesktopSwitch = 0x20;
    private static readonly TimeSpan EscapeHold = TimeSpan.FromSeconds(3);
    private readonly bool[] _down = new bool[256];
    private readonly bool[] _initiallyDown = new bool[256];
    private Dispatcher? _worker;
    private volatile bool _stopping;
    private bool _unlockRequested, _mouseShortcutCaptured;
    private long? _escapeDown;

    public bool Start()
    {
        if (shortcut == 0 || shortcut >= _down.Length) return false;
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "DocuFlow Input lock" };
        thread.Start();
        if (ready.Task.Wait(TimeSpan.FromMilliseconds(600)) && ready.Task.Result) return true;
        Dispose();
        return false;
    }

    private void Run(TaskCompletionSource<bool> ready)
    {
        IntPtr keyboard = IntPtr.Zero, mouse = IntPtr.Zero, desktopWatch = IntPtr.Zero;
        var module = Win32.GetModuleHandle(null);
        Win32.LowLevelProc keyboardProc = OnKeyboard, mouseProc = OnMouse;
        Win32.WinEventProc desktopProc = (_, _, _, _, _, _, _) => Dispose();
        _worker = Dispatcher.CurrentDispatcher;
        bool started = false;
        try
        {
            string? desktop = GetDesktopName(GetThreadDesktop(GetCurrentThreadId()));
            if (desktop is null || !IsInputDesktop(desktop) || _stopping) return;

            for (int key = 1; key < _down.Length; key++) _initiallyDown[key] = _down[key] = Win32.IsDown(key);
            keyboard = Win32.SetWindowsHookEx(13, keyboardProc, module, 0);
            if (keyboard == IntPtr.Zero) return;
            if (lockMouse || shortcut is 4 or 5 or 6)
            {
                mouse = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, mouseProc, module, 0);
                if (mouse == IntPtr.Zero) return;
            }

            desktopWatch = Win32.SetWinEventHook(DesktopSwitch, DesktopSwitch, IntPtr.Zero, desktopProc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
            long activated = Stopwatch.GetTimestamp();
            var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(125) };
            timer.Tick += (_, _) =>
            {
                if ((trial is { } time && Stopwatch.GetElapsedTime(activated) >= time) || !IsInputDesktop(desktop))
                    Dispose();
            };
            if (_stopping) return;
            started = true;
            timer.Start();
            ready.TrySetResult(true);
            try { Dispatcher.Run(); }
            finally { timer.Stop(); }
        }
        finally
        {
            _stopping = true;
            if (desktopWatch != IntPtr.Zero) Win32.UnhookWinEvent(desktopWatch);
            if (mouse != IntPtr.Zero) Win32.UnhookWindowsHookEx(mouse);
            if (keyboard != IntPtr.Zero) Win32.UnhookWindowsHookEx(keyboard);
            GC.KeepAlive(desktopProc);
            GC.KeepAlive(mouseProc);
            GC.KeepAlive(keyboardProc);
            ready.TrySetResult(false);
            if (started) released();
        }
    }

    private IntPtr OnKeyboard(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code != 0 || _stopping) return Win32.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        int key = Marshal.ReadInt32(lParam);
        if ((uint)key >= _down.Length) return 1;
        int flags = Marshal.ReadInt32(lParam, 8);
        bool down = (flags & 0x80) == 0;
        bool trusted = (flags & 0x02) == 0;
        bool pass = TrackPress(key, down, trusted);
        if (trusted && key == Escape)
        {
            if (down) _escapeDown ??= Stopwatch.GetTimestamp();
            else
            {
                if (_escapeDown is long start && Stopwatch.GetElapsedTime(start) >= EscapeHold) Dispose();
                _escapeDown = null;
            }
        }
        // Windows handles secure attention itself. Keep Delete out of the foreground app
        // if this chord is delivered to the hook, for example through a keyboard remapper.
        if (trusted && key == Delete && down && (CurrentModifiers & 3) == 3) Dispose();
        return pass ? Win32.CallNextHookEx(IntPtr.Zero, code, wParam, lParam) : 1;
    }

    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code != 0 || _stopping) return Win32.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        int message = wParam.ToInt32();
        int button = message switch
        {
            0x0201 or 0x0202 => 1, // Left
            0x0204 or 0x0205 => 2, // Right
            0x0207 or 0x0208 => 4, // Middle
            0x020b or 0x020c => Marshal.ReadInt32(lParam, 8) >> 16 == 1 ? 5 : 6,
            _ => 0,
        };
        bool pass = !lockMouse;
        if (button != 0)
        {
            bool down = message is 0x0201 or 0x0204 or 0x0207 or 0x020b;
            bool unmatchedShortcutRelease = !down && button == shortcut && !_down[button];
            bool trusted = (Marshal.ReadInt32(lParam, 12) & 0x02) == 0;
            bool consumeShortcut = false;
            if (button == shortcut)
            {
                if (down && !_down[button]) _mouseShortcutCaptured = trusted && CurrentModifiers == modifiers;
                consumeShortcut = _mouseShortcutCaptured;
                if (!down) _mouseShortcutCaptured = false;
            }
            bool priorRelease = TrackPress(button, down, trusted);
            pass = priorRelease || unmatchedShortcutRelease || (!lockMouse && !consumeShortcut);
        }
        return pass ? Win32.CallNextHookEx(IntPtr.Zero, code, wParam, lParam) : 1;
    }

    // Let the release of a key or button held before locking reach its original recipient.
    private bool TrackPress(int key, bool down, bool trusted)
    {
        bool freshPress = down && !_down[key];
        _down[key] = down;
        if (trusted && freshPress && key == shortcut && CurrentModifiers == modifiers) _unlockRequested = true;
        if (_unlockRequested && !_down[(int)shortcut] && (CurrentModifiers & modifiers) == 0) Dispose();
        if (down || !_initiallyDown[key]) return false;
        _initiallyDown[key] = false;
        return true;
    }

    private uint CurrentModifiers =>
        (_down[0xa4] || _down[0xa5] ? 1u : 0) |  // Left/right Alt
        (_down[0xa2] || _down[0xa3] ? 2u : 0) |  // Left/right Ctrl
        (_down[0xa0] || _down[0xa1] ? 4u : 0) |  // Left/right Shift
        (_down[0x5b] || _down[0x5c] ? 8u : 0);   // Left/right Windows

    public void Dispose()
    {
        if (_stopping) return;
        _stopping = true;
        _worker?.BeginInvokeShutdown(DispatcherPriority.Send);
    }

    private static bool IsInputDesktop(string expected)
    {
        IntPtr desktop = OpenInputDesktop(0, false, 1 /* DESKTOP_READOBJECTS */);
        if (desktop == IntPtr.Zero) return false;
        try { return string.Equals(GetDesktopName(desktop), expected, StringComparison.OrdinalIgnoreCase); }
        finally { CloseDesktop(desktop); }
    }

    private static string? GetDesktopName(IntPtr desktop)
    {
        var name = new StringBuilder(256);
        return GetUserObjectInformation(desktop, 2 /* UOI_NAME */, name, name.Capacity * sizeof(char), out _)
            ? name.ToString() : null;
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(uint threadId);
    [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder data, int length, out int needed);
}
