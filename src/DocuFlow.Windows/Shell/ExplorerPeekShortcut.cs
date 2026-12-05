using System.Runtime.InteropServices;
using System.Windows.Threading;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>Listens for a fresh, unmodified Space press in an Explorer file view.</summary>
public sealed class ExplorerPeekShortcut(Dispatcher dispatcher, Action<ExplorerPeekShortcut.Request> toggle) : IDisposable
{
    public readonly record struct Request(IntPtr Window, IntPtr Focus);

    private Dispatcher? _hookDispatcher;
    private volatile bool _disposed;
    private bool _spaceDown;

    public bool Start()
    {
        var ready = new TaskCompletionSource<Dispatcher?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Win32.LowLevelProc callback = OnKey;
            var hook = Win32.SetWindowsHookEx(13, callback, Win32.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) { ready.SetResult(null); return; }
            try
            {
                _spaceDown = Win32.IsDown(0x20);
                ready.SetResult(Dispatcher.CurrentDispatcher);
                Dispatcher.Run();
            }
            finally
            {
                Win32.UnhookWindowsHookEx(hook);
                GC.KeepAlive(callback);
            }
        }) { IsBackground = true, Name = "DocuFlow Peek shortcut" };
        thread.Start();
        _hookDispatcher = ready.Task.GetAwaiter().GetResult();
        return _hookDispatcher is not null;
    }

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        const int keyDown = 0x100, keyUp = 0x101, systemKeyDown = 0x104, systemKeyUp = 0x105;
        const int lowerIntegrityInjected = 0x02;
        if (code == 0 && !_disposed && Marshal.ReadInt32(data) == 0x20 && (Marshal.ReadInt32(data, 8) & lowerIntegrityInjected) == 0)
        {
            int kind = message.ToInt32();
            if (kind is keyUp or systemKeyUp) _spaceDown = false;
            else if ((kind is keyDown or systemKeyDown) && !_spaceDown)
            {
                _spaceDown = true;
                if (kind == keyDown && !Win32.IsDown(0x10) && !Win32.IsDown(0x11) && !Win32.IsDown(0x12) &&
                    !Win32.IsDown(0x5b) && !Win32.IsDown(0x5c) && ExplorerSelection.GetPeekFocus() is { } request)
                    dispatcher.BeginInvoke(() => { if (!_disposed) toggle(request); });
            }
        }
        // Selection checks happen after the hook. Windows still delivers Space to Explorer normally.
        return Win32.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    public void Dispose()
    {
        _disposed = true;
        _hookDispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        _hookDispatcher = null;
    }
}
