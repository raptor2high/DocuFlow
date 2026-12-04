using System.Runtime.InteropServices;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>Detects competing input during a single clipboard lookup. It only sets a flag and always forwards input.</summary>
internal sealed class CopyInputGuard : IDisposable
{
    private const int WhKeyboardLowLevel = 13;
    private readonly Win32.LowLevelProc _keyboardCallback;
    private readonly Win32.LowLevelProc _mouseCallback;
    private readonly IntPtr _keyboard;
    private readonly IntPtr _mouse;

    public CopyInputGuard()
    {
        _keyboardCallback = OnKeyboard;
        _mouseCallback = OnMouse;
        IntPtr module = Win32.GetModuleHandle(null);
        _keyboard = Win32.SetWindowsHookEx(WhKeyboardLowLevel, _keyboardCallback, module, 0);
        _mouse = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _mouseCallback, module, 0);
    }

    public IntPtr Marker { get; } = new(Random.Shared.Next(1, int.MaxValue));
    public bool IsActive => _keyboard != IntPtr.Zero && _mouse != IntPtr.Zero;
    public bool Interrupted { get; private set; }

    private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
    {
        const int keyDown = 0x0100, systemKeyDown = 0x0104;
        if (code == 0 && message.ToInt32() is keyDown or systemKeyDown)
        {
            var input = Marshal.PtrToStructure<KeyboardInput>(data);
            if (input.ExtraInfo != Marker) Interrupted = true;
        }
        return Win32.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        const int middleDown = 0x0207, sideDown = 0x020B, wheel = 0x020A, horizontalWheel = 0x020E;
        if (code == 0 && message.ToInt32() is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or middleDown or sideDown or wheel or horizontalWheel)
            Interrupted = true;
        return Win32.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    public void Dispose()
    {
        if (_mouse != IntPtr.Zero) Win32.UnhookWindowsHookEx(_mouse);
        if (_keyboard != IntPtr.Zero) Win32.UnhookWindowsHookEx(_keyboard);
        GC.KeepAlive(_mouseCallback);
        GC.KeepAlive(_keyboardCallback);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public uint VirtualKey, ScanCode, Flags, Time;
        public IntPtr ExtraInfo;
    }
}
