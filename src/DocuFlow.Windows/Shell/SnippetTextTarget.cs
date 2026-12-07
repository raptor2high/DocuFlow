using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>Inspects only the visible caret in a focused, editable, non-password control.</summary>
public sealed record SnippetTextTarget(ClipboardPasteTarget Window, int[] Element, string BeforeCaret, Point Anchor)
{
    private int? NativeCaret { get; init; }

    public static SnippetTextTarget? Read(ClipboardPasteTarget target, int lookBehind)
    {
        if (ClipboardPasteTarget.Capture() != target) return null;
        // Standard Windows Edit controls expose a reliable native caret even with no TextPattern provider.
        if (Win32.ClassNameOf(target.Focus).Equals("Edit", StringComparison.OrdinalIgnoreCase))
            return ReadNativeEdit(target, lookBehind);
        try
        {
            if (AutomationElement.FocusedElement is not { } focused) return null;
            var current = focused.Current;
            if (!current.HasKeyboardFocus || !current.IsEnabled || current.IsPassword) return null;
            // A browser or editor may put the Text pattern on the parent of its focused edit element.
            bool editable = current.ControlType == ControlType.Edit;
            var patterns = new List<TextPattern>();
            for (AutomationElement? element = focused; element is not null; element = TreeWalker.RawViewWalker.GetParent(element))
            {
                var info = element.Current;
                if (info.IsPassword || !info.IsEnabled) return null;
                if (!editable && info.ControlType == ControlType.Edit) editable = true;
                if (element.Equals(focused) && element.TryGetCurrentPattern(ValuePattern.Pattern, out var value) && value is ValuePattern field)
                {
                    if (field.Current.IsReadOnly) return null;
                    editable = true;
                }
                if (element.TryGetCurrentPattern(TextPattern.Pattern, out var text) && text is TextPattern pattern) patterns.Add(pattern);
                if (info.ControlType == ControlType.Window || info.NativeWindowHandle == target.Window.ToInt64()) break;
            }
            foreach (var pattern in patterns)
            {
                if (pattern.GetSelection() is not [var caret]) continue;
                if (caret.CompareEndpoints(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End) != 0) return null;
                if (caret.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool readOnly ? readOnly : !editable) continue;

                var tail = caret.Clone();
                tail.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -lookBehind);
                // UIA moves in displayed characters, while GetText measures UTF-16 code units.
                string source = tail.GetText(lookBehind * 8);
                if (source.Length == 0 || source.Length == lookBehind * 8) continue;
                if (source.Length > lookBehind) source = source[^lookBehind..];
                var anchor = TextAnchor(caret) ?? ExplorerSelection.FocusedCaret(target.Window, target.Focus) ??
                    FieldAnchor(current.BoundingRectangle);
                if (anchor is not null && ClipboardPasteTarget.Capture() == target && focused.Equals(AutomationElement.FocusedElement))
                    return new(target, focused.GetRuntimeId(), source, anchor.Value);
            }
            return null;
        }
        catch (Exception ex) when (ex is COMException or ElementNotAvailableException or InvalidOperationException or
            NotSupportedException or TimeoutException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static Point? TextAnchor(TextPatternRange caret)
    {
        var bounds = caret.GetBoundingRectangles();
        if (bounds.Length == 0)
        {
            var previous = caret.Clone();
            previous.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
            bounds = previous.GetBoundingRectangles();
        }
        return bounds.Length != 0 && IsVisible(bounds[^1]) ? bounds[^1].BottomRight : null;
    }

    private static Point? FieldAnchor(Rect bounds) => IsVisible(bounds) ? bounds.BottomLeft : null;
    private static bool IsVisible(Rect bounds) => !bounds.IsEmpty && bounds.Height > 0 && double.IsFinite(bounds.Bottom);

    private static SnippetTextTarget? ReadNativeEdit(ClipboardPasteTarget target, int lookBehind)
    {
        const int styleIndex = -16, excludedStyles = 0x20 | 0x800 | 0x08000000;
        const int getSelection = 0xb0, getLength = 0x0e, getText = 0x0d;
        const uint abortIfHung = 2, timeout = 80;
        const int maxFieldLength = 8192;
        IntPtr handle = target.Focus;
        if ((Win32.GetWindowLongPtr(handle, styleIndex).ToInt64() & excludedStyles) != 0 ||
            !ReadSelection(out int caret) || caret == 0 || caret > maxFieldLength ||
            SendMessageTimeout(handle, getLength, IntPtr.Zero, IntPtr.Zero, abortIfHung, timeout, out var length) == IntPtr.Zero ||
            length.ToInt64() < caret || length.ToInt64() > maxFieldLength) return null;

        int first = Math.Max(0, caret - lookBehind);
        string text;
        unsafe
        {
            char* buffer = stackalloc char[caret + 1];
            if (SendMessageTimeout(handle, getText, new IntPtr(caret + 1), (IntPtr)buffer, abortIfHung, timeout, out var read) == IntPtr.Zero ||
                read.ToInt64() != caret) return null;
            text = new string(buffer + first, 0, caret - first);
        }
        if (ClipboardPasteTarget.Capture() != target || !ReadSelection(out int currentCaret) || currentCaret != caret)
            return null;
        var anchor = ExplorerSelection.FocusedCaret(target.Window, handle);
        if (anchor is null && Win32.GetWindowRect(handle, out var bounds) && bounds.Height > 0) anchor = new(bounds.Left, bounds.Bottom);
        return anchor is null ? null : new(target, [], text, anchor.Value) { NativeCaret = caret };

        bool ReadSelection(out int start) => SendMessageTimeout(handle, getSelection, out start, out int end,
            abortIfHung, timeout, out _) != IntPtr.Zero && start == end;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr first, IntPtr second, uint flags, uint timeout, out IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr window, int message, out int first, out int second, uint flags, uint timeout, out IntPtr value);

    public bool SameCaret(SnippetTextTarget other) => Window == other.Window && Element.SequenceEqual(other.Element) &&
        NativeCaret == other.NativeCaret && string.Equals(BeforeCaret, other.BeforeCaret, StringComparison.Ordinal) &&
        (Anchor - other.Anchor).Length <= 3;

    public static void PassTab() => VsCodeSelection.Press([0x09], IntPtr.Zero);

    public static string? ReadClipboardText()
    {
        var text = ClipboardHistoryFormats.ReadSnippetText(4096);
        return text is not null && text.All(c => c is '\n' or '\r' or '\t' || !char.IsControl(c)) ? text : null;
    }

    public static bool ReplaceShortcut(int length, string text)
    {
        var input = new INPUT[2 * (length + text.Length)];
        int index = 0;
        for (int i = 0; i < length; i++) AddKey(0x08, 0, 0);
        // Unicode packets preserve the keyboard layout and avoid changing the user's clipboard.
        foreach (char ch in text) AddKey(0, ch, 0x04);
        return SendInput((uint)input.Length, input, Marshal.SizeOf<INPUT>()) == input.Length;

        void AddKey(ushort vk, ushort scan, uint flags)
        {
            input[index++] = new() { Type = 1, Data = new() { Keyboard = new(vk, scan, flags, 0, UIntPtr.Zero) } };
            input[index++] = new() { Type = 1, Data = new() { Keyboard = new(vk, scan, flags | 0x02, 0, UIntPtr.Zero) } };
        }
    }

    public static Task<bool> PasteSnippetAsync(IntPtr owner, string text, int length, Func<bool> stillHere) =>
        VsCodeSelection.PasteSnippetAsync(owner, text, length, stillHere);

    internal static bool PasteOverShortcut(int length)
    {
        var input = new INPUT[2 * length + 6];
        int index = 0;
        AddKey(0xa0, scan: 0x2a);
        for (int i = 0; i < length; i++) { AddKey(0x25, scan: 0x4b, flags: 0x01); AddKey(0x25, scan: 0x4b, flags: 0x01, up: true); }
        AddKey(0xa0, scan: 0x2a, up: true);
        AddKey(0xa2, scan: 0x1d);
        AddKey(0x56, scan: 0x2f);
        AddKey(0x56, scan: 0x2f, up: true);
        AddKey(0xa2, scan: 0x1d, up: true);
        return SendInput((uint)input.Length, input, Marshal.SizeOf<INPUT>()) == input.Length;

        void AddKey(ushort vk, ushort scan, uint flags = 0, bool up = false) =>
            input[index++] = new() { Type = 1, Data = new() { Keyboard = new(vk, scan, flags | (up ? 0x02u : 0), 0, UIntPtr.Zero) } };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct KeyboardInput(ushort Key, ushort Scan, uint Flags, uint Time, UIntPtr Extra);
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct MouseInput(int X, int Y, uint Data, uint Flags, uint Time, UIntPtr Extra);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);
}
