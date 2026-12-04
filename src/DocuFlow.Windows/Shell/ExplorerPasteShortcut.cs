using System.Runtime.InteropServices;
using System.Windows.Threading;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>Observes Ctrl+V in an Explorer file view and leaves Windows in charge of delivering the keystroke.</summary>
public sealed class ExplorerPasteShortcut(Dispatcher appDispatcher, Action<ExplorerPasteShortcut.Request> paste) : IDisposable
{
    public readonly record struct Request(IntPtr Window, IntPtr Focus, uint ClipboardSequence);

    private const int WhKeyboardLowLevel = 13;
    private const int KeyDown = 0x0100, KeyUp = 0x0101, SystemKeyUp = 0x0105;
    private const uint V = 'V', Injected = 0x10;
    private const int Control = 0x11, Shift = 0x10, Alt = 0x12, LeftWindows = 0x5b, RightWindows = 0x5c;

    private Dispatcher? _hookDispatcher;
    private volatile bool _disposed;
    private bool _vDown;

    public bool Start()
    {
        var ready = new TaskCompletionSource<Dispatcher?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => RunHook(ready)) { IsBackground = true, Name = "DocuFlow Explorer paste shortcut" };
        thread.Start();
        _hookDispatcher = ready.Task.GetAwaiter().GetResult();
        return _hookDispatcher is not null;
    }

    private void RunHook(TaskCompletionSource<Dispatcher?> ready)
    {
        Win32.LowLevelProc callback = OnKey;
        IntPtr hook = Win32.SetWindowsHookEx(WhKeyboardLowLevel, callback, Win32.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero)
        {
            Diagnostics.Write($"Explorer paste shortcut could not start ({Marshal.GetLastWin32Error()})");
            ready.SetResult(null);
            return;
        }
        try
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }
        finally
        {
            Win32.UnhookWindowsHookEx(hook);
            GC.KeepAlive(callback);
        }
    }

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code == 0 && !_disposed)
        {
            var key = Marshal.PtrToStructure<KeyboardEvent>(lParam);
            if (key.VirtualKey == V && (key.Flags & Injected) == 0)
            {
                int message = wParam.ToInt32();
                if (message is KeyUp or SystemKeyUp)
                    _vDown = false;
                else if (message == KeyDown && !_vDown)
                {
                    _vDown = true;
                    if (Win32.IsDown(Control) && !Win32.IsDown(Shift) && !Win32.IsDown(Alt) &&
                        !Win32.IsDown(LeftWindows) && !Win32.IsDown(RightWindows) &&
                        ExplorerSelection.GetPasteFocus() is { } focus)
                    {
                        var request = new Request(focus.Window, focus.Focus, ClipboardSequence);
                        appDispatcher.BeginInvoke(() => { if (!_disposed) paste(request); });
                    }
                }
            }
        }
        return Win32.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    public static uint ClipboardSequence => GetClipboardSequenceNumber();

    public void Dispose()
    {
        _disposed = true;
        _hookDispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        _hookDispatcher = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardEvent
    {
        public uint VirtualKey, ScanCode, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
}
