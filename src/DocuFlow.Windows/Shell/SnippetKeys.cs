using System.Runtime.InteropServices;
using System.Windows.Threading;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>Notifies the app of editing activity without decoding or collecting keystrokes.</summary>
public sealed class SnippetKeys(Dispatcher ui, Action<long, bool> changed, Action<long> accept) : IDisposable
{
    private sealed record Offer(ClipboardPasteTarget Target, long Revision);
    private Dispatcher? _hookDispatcher;
    private volatile Offer? _offer;
    private volatile bool _closed;
    private bool _tabConsumed;
    private long _revision;
    public long Revision => Interlocked.Read(ref _revision);

    public bool Start()
    {
        var ready = new TaskCompletionSource<Dispatcher?>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            Win32.LowLevelProc key = OnKey, mouse = OnMouse;
            Win32.WinEventProc foreground = (_, _, _, _, _, _, _) => Notify(false);
            IntPtr module = Win32.GetModuleHandle(null);
            var keyboard = Win32.SetWindowsHookEx(13, key, module, 0);
            var pointer = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, mouse, module, 0);
            var focus = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, foreground, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
            const uint objectFocus = 0x8005;
            var elementFocus = Win32.SetWinEventHook(objectFocus, objectFocus, IntPtr.Zero, foreground, 0, 0,
                Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);
            try
            {
                if (keyboard == IntPtr.Zero || pointer == IntPtr.Zero || focus == IntPtr.Zero)
                {
                    ready.SetResult(null);
                    return;
                }
                ready.SetResult(Dispatcher.CurrentDispatcher);
                Dispatcher.Run();
            }
            finally
            {
                if (keyboard != IntPtr.Zero) Win32.UnhookWindowsHookEx(keyboard);
                if (pointer != IntPtr.Zero) Win32.UnhookWindowsHookEx(pointer);
                if (focus != IntPtr.Zero) Win32.UnhookWinEvent(focus);
                if (elementFocus != IntPtr.Zero) Win32.UnhookWinEvent(elementFocus);
                GC.KeepAlive(key);
                GC.KeepAlive(mouse);
                GC.KeepAlive(foreground);
            }
        }) { IsBackground = true, Name = "DocuFlow snippet controls" }.Start();
        _hookDispatcher = ready.Task.GetAwaiter().GetResult();
        return _hookDispatcher is not null;
    }

    public void Arm(ClipboardPasteTarget target, long revision) => _offer = new(target, revision);
    public void Disarm() => _offer = null;

    public static bool ModifiersDown() => Win32.IsDown(0x10) || Win32.IsDown(0x11) ||
        Win32.IsDown(0x12) || Win32.IsDown(0x5b) || Win32.IsDown(0x5c);

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        const int down = 0x0100, up = 0x0101, systemDown = 0x0104, systemUp = 0x0105, tab = 0x09;
        const int injected = 0x10, lowerIntegrityInjected = 0x02;
        if (code == 0 && !_closed)
        {
            int key = Marshal.ReadInt32(data), kind = message.ToInt32();
            int flags = Marshal.ReadInt32(data, 8);
            if ((flags & (injected | lowerIntegrityInjected)) != 0)
                return Win32.CallNextHookEx(IntPtr.Zero, code, message, data);
            if (key == tab && _tabConsumed)
            {
                if (kind is up or systemUp) _tabConsumed = false;
                return new IntPtr(1);
            }
            if (kind is down or systemDown && key is not (0x10 or 0xa0 or 0xa1))
            {
                if (key == tab && kind == down && !ModifiersDown() && _offer is { } offer &&
                    offer.Revision == Revision && ClipboardPasteTarget.Capture() == offer.Target)
                {
                    _offer = null;
                    _tabConsumed = true;
                    long confirmation = Interlocked.Increment(ref _revision);
                    ui.BeginInvoke(() => { if (!_closed) accept(confirmation); });
                    return new IntPtr(1);
                }

                // This class only distinguishes editing activity from navigation and command keys.
                bool typing = kind == down && !Win32.IsDown(0x11) && !Win32.IsDown(0x12) &&
                    !Win32.IsDown(0x5b) && !Win32.IsDown(0x5c) &&
                    (key is 0x08 or 0x20 or >= 0x30 and <= 0x5a or >= 0x60 and <= 0x6f or >= 0xba and <= 0xe2 or 0xe5 or 0xe7);
                Notify(typing);
            }
        }
        return Win32.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        if (code == 0 && message.ToInt32() is 0x0201 or 0x0204 or 0x0207 or 0x020a or 0x020b or 0x020e)
            Notify(false);
        return Win32.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private void Notify(bool typing)
    {
        _offer = null;
        long revision = Interlocked.Increment(ref _revision);
        if (!_closed) ui.BeginInvoke(() => { if (!_closed && revision == Revision) changed(revision, typing); });
    }

    public void Dispose()
    {
        _closed = true;
        Disarm();
        _hookDispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        _hookDispatcher = null;
    }
}
