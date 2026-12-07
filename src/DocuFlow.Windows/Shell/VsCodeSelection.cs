using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>
/// The files selected in VS Code (and editors built on it: Cursor, Windsurf, VSCodium) for Ctrl+Alt+Space. VS Code
/// doesn't share its selection with other apps, but its own "Copy Path" command (Shift+Alt+C on Windows) copies the
/// full paths of the items selected in its Explorer, or of the open file when an editor has focus. DocuFlow presses
/// it and restores the clipboard only while it still belongs to that copy.
/// </summary>
public static class VsCodeSelection
{
    private static readonly HashSet<string> Editors = new(StringComparer.OrdinalIgnoreCase)
    {
        "Code", "Code - Insiders", "VSCodium", "Cursor", "Windsurf",
    };

    public static IntPtr ForegroundWindow => GetForegroundWindow();

    /// <summary>True when the captured window belongs to VS Code or an editor built on it.</summary>
    public static bool IsEditorWindow(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        GetWindowThreadProcessId(window, out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return Editors.Contains(p.ProcessName); }
        catch { return false; }
    }

    /// <summary>
    /// The selected items' paths, or null if something changed while waiting for the copy.
    /// </summary>
    public static Task<IReadOnlyList<string>?> ReadAsync(IntPtr clipboardOwner, IntPtr window, Func<bool> isCurrent) =>
        CopyAndReadAsync(clipboardOwner, window, isCurrent, [VK_SHIFT, VK_MENU, 0x43], ReadPathsFromText);

    /// <summary>
    /// File Explorer views such as Home and Gallery can supply files with Ctrl+C.
    /// </summary>
    public static Task<IReadOnlyList<string>?> ReadExplorerCopyAsync(IntPtr clipboardOwner, IntPtr window, Func<bool> isCurrent) =>
        CopyAndReadAsync(clipboardOwner, window, isCurrent, [VK_CONTROL, 0x43], ReadFileList);

    private static async Task<IReadOnlyList<string>?> CopyAndReadAsync(IntPtr clipboardOwner, IntPtr window,
        Func<bool> isCurrent, ushort[] keys, Func<List<string>?> read)
    {
        IntPtr focus = ExplorerSelection.FocusedChild(window);
        bool SameTarget() => isCurrent() && GetForegroundWindow() == window && ExplorerSelection.FocusedChild(window) == focus;
        if (focus == IntPtr.Zero || GetWindowThreadProcessId(window, out uint processId) == 0) return null;

        // Let the shortcut keys go before sending the app's own Copy command.
        for (int i = 0; i < 100 && ModifiersDown() && SameTarget(); i++) await Task.Delay(15);
        if (!SameTarget() || ModifiersDown()) return null;

        using var input = new CopyInputGuard();
        if (!input.IsActive) return [];
        if (keys[0] == VK_CONTROL && !await Task.Run(() => ExplorerSelection.IsExplorerListFocused(window))) return [];
        using var saved = await Task.Run(() => Snapshot(clipboardOwner));
        if (!SameTarget() || input.Interrupted) return null;
        if (saved is null)
        {
            Diagnostics.Write("Selection copy skipped: original clipboard could not be preserved");
            return [];
        }
        if (ClipboardState.Current != saved.State) return null;

        if (!Press(keys, input.Marker)) return [];
        for (int i = 0; i < 60; i++)
        {
            var changed = ClipboardState.Current;
            if (changed != saved.State)
            {
                // Use only the first observed change from the target. Later changes are never ours to restore over.
                GetWindowThreadProcessId(changed.Owner, out uint writer);
                if (input.Interrupted || writer != processId) return null;

                var paths = await Task.Run(() => ReadCopyAndRestore(clipboardOwner, changed, saved, read));
                return SameTarget() && !input.Interrupted ? paths : null;
            }
            if (!SameTarget() || input.Interrupted) return null;
            await Task.Delay(15);
        }
        return [];
    }

    private static IReadOnlyList<string>? ReadCopyAndRestore(IntPtr owner, ClipboardState copy, ClipboardBackup backup,
        Func<List<string>?> read)
    {
        if (!Open(owner)) return null;
        List<string>? paths;
        try
        {
            // Check under the same clipboard lock used to read and restore. Another writer cannot slip in between.
            if (ClipboardState.Current != copy) return null;
            paths = read();
            // Reading delayed data can advance the sequence while this thread holds the clipboard open.
            if (paths is not { Count: > 0 } || paths.Any(path => !Path.IsPathFullyQualified(path)) ||
                GetClipboardOwner() != copy.Owner || !backup.Restore())
                return null;
        }
        finally { CloseClipboard(); }

        return paths.Where(path => File.Exists(path) || Directory.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool ModifiersDown() =>
        IsDown(VK_CONTROL) || IsDown(VK_MENU) || IsDown(VK_SHIFT) || IsDown(VK_LWIN) || IsDown(VK_RWIN) || IsDown(VK_SPACE);

    /// <summary>Presses the keys in order, then lets go of them in reverse.</summary>
    internal static bool Press(ushort[] keys, IntPtr marker)
    {
        INPUT Key(ushort vk, bool up) => new()
        {
            type = INPUT_KEYBOARD,
            ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0, dwExtraInfo = marker },
        };
        var inputs = keys.Select(k => Key(k, false)).Concat(keys.Reverse().Select(k => Key(k, true))).ToArray();
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) == inputs.Length;
    }

    /// <summary>Pastes a multiline snippet, restoring every original clipboard format if we still own the temporary value.</summary>
    internal static async Task<bool> PasteSnippetAsync(IntPtr owner, string text, int shortcutLength, Func<bool> stillHere)
    {
        if (owner == IntPtr.Zero) return false;
        using var backup = await Task.Run(() => Snapshot(owner));
        if (backup is null || !stillHere() || ClipboardState.Current != backup.State) return false;

        var formats = new ClipboardFormatBytes[] { new(CF_UNICODETEXT, Encoding.Unicode.GetBytes(text.ReplaceLineEndings("\r\n") + '\0')) };
        var item = new ClipboardHistoryEntry(ClipboardItemKind.Text, "", "", formats);
        var write = await Task.Run(() => ClipboardHistoryFormats.Restore(owner, item, backup.State.Sequence, CancellationToken.None));
        if (write.Sequence == 0) return false;
        var staged = new ClipboardState(write.Sequence, owner);
        bool sent = false;
        try
        {
            if (write.Result != ClipboardRestore.Restored || !stillHere() || ClipboardState.Current != staged) return false;
            sent = SnippetTextTarget.PasteOverShortcut(shortcutLength);
            // Browsers and Office can read the paste asynchronously. Keep the temporary value available briefly.
            if (sent) await Task.Delay(400);
            return sent;
        }
        finally
        {
            await Task.Run(() =>
            {
                if (!Open(owner)) return;
                try { if (ClipboardState.Current == staged) backup.Restore(); }
                finally { CloseClipboard(); }
            });
        }
    }

    /// <summary>The paths in a copied file list. The caller holds the clipboard open.</summary>
    private static List<string>? ReadFileList()
    {
        IntPtr h = GetClipboardData(CF_HDROP);
        if (h == IntPtr.Zero) return null;
        var paths = new List<string>();
        uint count = DragQueryFile(h, 0xFFFFFFFF, null, 0);
        for (uint i = 0; i < count; i++)
        {
            var name = new StringBuilder((int)DragQueryFile(h, i, null, 0) + 1);
            if (DragQueryFile(h, i, name, (uint)name.Capacity) == 0) return null;
            paths.Add(name.ToString());
        }
        return paths;
    }

    // ------------------------------------------------------------------ clipboard snapshot and restore

    private readonly record struct ClipboardState(uint Sequence, IntPtr Owner)
    {
        public static ClipboardState Current => new(GetClipboardSequenceNumber(), GetClipboardOwner());
    }

    /// <summary>Copies every restorable format and allocates the replacement handles before sending Copy.</summary>
    private static ClipboardBackup? Snapshot(IntPtr owner)
    {
        if (!Open(owner)) return null;
        var backup = new ClipboardBackup();
        bool complete = false;
        try
        {
            var formats = new List<uint>();
            for (uint f = EnumClipboardFormats(0); f != 0; f = EnumClipboardFormats(f))
                formats.Add(f);
            if (Marshal.GetLastPInvokeError() != 0) return null;

            bool hasDib = formats.Contains(CF_DIB) || formats.Contains(CF_DIBV5);
            int remaining = MaxClipboardBytes;
            foreach (uint format in formats)
            {
                // Windows can recreate the bitmap and palette from the saved DIB.
                if (hasDib && (format is CF_BITMAP or CF_PALETTE)) continue;
                if (IsHandleFormat(format) || !backup.Save(format, ref remaining)) return null;
            }
            backup.State = ClipboardState.Current;
            complete = backup.State.Sequence != 0;
            return complete ? backup : null;
        }
        finally
        {
            CloseClipboard();
            if (!complete) backup.Dispose();
        }
    }

    private sealed class ClipboardBackup : IDisposable
    {
        private readonly List<(uint Format, IntPtr Memory)> _formats = [];
        public ClipboardState State { get; set; }

        public unsafe bool Save(uint format, ref int remaining)
        {
            IntPtr source = GetClipboardData(format);
            nuint size = GlobalSize(source);
            if (size == 0 || size > (nuint)remaining) return false;
            IntPtr bytes = GlobalLock(source);
            if (bytes == IntPtr.Zero) return false;
            IntPtr replacement = IntPtr.Zero;
            try
            {
                replacement = GlobalAlloc(GMEM_MOVEABLE, size);
                IntPtr destination = GlobalLock(replacement);
                if (destination == IntPtr.Zero) return false;
                new ReadOnlySpan<byte>(bytes.ToPointer(), (int)size).CopyTo(new Span<byte>(destination.ToPointer(), (int)size));
                GlobalUnlock(replacement);
                _formats.Add((format, replacement));
                replacement = IntPtr.Zero;
                remaining -= (int)size;
                return true;
            }
            finally
            {
                GlobalUnlock(source);
                if (replacement != IntPtr.Zero) GlobalFree(replacement);
            }
        }

        public bool Restore()
        {
            if (!EmptyClipboard()) return false;
            bool restored = true;
            for (int i = 0; i < _formats.Count; i++)
            {
                var (format, memory) = _formats[i];
                if (SetClipboardData(format, memory) != IntPtr.Zero) _formats[i] = (format, IntPtr.Zero);
                else restored = false;
            }
            if (!restored) Diagnostics.Write("Windows could not restore every clipboard format after reading a shortcut selection");
            return restored;
        }

        public void Dispose()
        {
            foreach (var (_, memory) in _formats)
                if (memory != IntPtr.Zero) GlobalFree(memory);
            _formats.Clear();
        }
    }

    private static List<string>? ReadPathsFromText()
    {
        IntPtr h = GetClipboardData(CF_UNICODETEXT);
        nuint length = GlobalSize(h) / sizeof(char);
        if (length == 0 || length > MaxClipboardBytes / sizeof(char)) return null;
        IntPtr p = GlobalLock(h);
        if (p == IntPtr.Zero) return null;
        try
        {
            string text = Marshal.PtrToStringUni(p, (int)length);
            int end = text.IndexOf('\0');
            if (end >= 0) text = text[..end];
            return text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim().Trim('"')).Where(line => line.Length > 0).ToList();
        }
        finally { GlobalUnlock(h); }
    }

    /// <summary>Another app may hold the clipboard for a moment: retry briefly.</summary>
    private static bool Open(IntPtr owner)
    {
        for (int i = 0; i < 10; i++)
        {
            if (OpenClipboard(owner)) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    private static bool IsHandleFormat(uint f) =>
        f is CF_BITMAP or CF_METAFILEPICT or CF_PALETTE or CF_ENHMETAFILE or CF_OWNERDISPLAY
            or CF_DSPBITMAP or CF_DSPMETAFILEPICT or CF_DSPENHMETAFILE
        || f is >= CF_PRIVATEFIRST and <= CF_GDIOBJLAST;

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    // ------------------------------------------------------------------ interop

    private const ushort VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_SPACE = 0x20, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private const int MaxClipboardBytes = 64 * 1024 * 1024;
    private const uint CF_HDROP = 15, CF_BITMAP = 2, CF_METAFILEPICT = 3, CF_DIB = 8, CF_PALETTE = 9,
        CF_UNICODETEXT = 13, CF_ENHMETAFILE = 14, CF_DIBV5 = 17,
        CF_OWNERDISPLAY = 0x80, CF_DSPBITMAP = 0x82, CF_DSPMETAFILEPICT = 0x83, CF_DSPENHMETAFILE = 0x8E,
        CF_PRIVATEFIRST = 0x200, CF_GDIOBJLAST = 0x3FF;
    private const uint GMEM_MOVEABLE = 0x2, INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    /// <summary>INPUT with its union sized for the largest member (MOUSEINPUT), as Windows expects.</summary>
    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public KEYBDINPUT ki;
        [FieldOffset(8)] public MOUSEINPUT mi;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr data);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr mem);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder? file, uint size);
}
