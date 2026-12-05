using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>The foreground window and focused native control at the moment the wheel opens.</summary>
public sealed record ClipboardPasteTarget(IntPtr Window, IntPtr Focus, uint Thread, uint Process)
{
    public static ClipboardPasteTarget? Capture()
    {
        IntPtr window = VsCodeSelection.ForegroundWindow;
        if (window == IntPtr.Zero) return null;
        var focus = ExplorerSelection.FocusedChild(window);
        uint thread = Win32.GetWindowThreadProcessId(window, out uint process);
        return focus == IntPtr.Zero || thread == 0 ? null : new(window, focus, thread, process);
    }

    public static bool IsCurrent(uint sequence) => sequence != 0 && ClipboardHistoryFormats.Sequence == sequence;

    public async Task<bool> TryPasteAsync(IntPtr wheel, uint sequence, CancellationToken token, Func<bool> allowPaste)
    {
        bool IsExpectedWindow() => Win32.GetWindowThreadProcessId(Window, out uint process) == Thread && process == Process;
        bool CanContinue() => !token.IsCancellationRequested && IsCurrent(sequence) && allowPaste();
        for (int i = 0; i < 35 && ModifiersDown() && CanContinue() && VsCodeSelection.ForegroundWindow == wheel; i++)
            await Task.Delay(15);

        if (!CanContinue() || ModifiersDown() || VsCodeSelection.ForegroundWindow != wheel || !IsExpectedWindow()) return false;
        // The wheel still owns the foreground. Attempt the handoff only once, then verify Windows restored the original focus.
        Win32.SetForegroundWindow(Window);
        for (int i = 0; i < 12 && CanContinue() && (VsCodeSelection.ForegroundWindow == wheel ||
                 (VsCodeSelection.ForegroundWindow == Window && ExplorerSelection.FocusedChild(Window) == IntPtr.Zero)); i++)
            await Task.Delay(15);

        return CanContinue() && IsExpectedWindow() && VsCodeSelection.ForegroundWindow == Window &&
            ExplorerSelection.FocusedChild(Window) == Focus && !ModifiersDown() &&
            VsCodeSelection.Press([Win32.VK_CONTROL, 0x56], IntPtr.Zero);
    }

    private static bool ModifiersDown() => Win32.IsDown(Win32.VK_CONTROL) || Win32.IsDown(Win32.VK_SHIFT) ||
        Win32.IsDown(0x12) || Win32.IsDown(0x5b) || Win32.IsDown(0x5c) || Win32.IsDown(0x56);
}
