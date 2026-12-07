using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DocuFlow.Windows.Shell;

/// <summary>Reads and restores owned byte copies of standard Windows clipboard formats.</summary>
internal static class ClipboardHistoryFormats
{
    private const uint Unicode = 13, Dib = 8, DibV5 = 17, FileDrop = 15;
    private const int MaxItemBytes = 32 * 1024 * 1024, MaxTextBytes = 2 * 1024 * 1024, MaxPaths = 512;
    private static readonly uint Png = RegisterClipboardFormat("PNG"), Html = RegisterClipboardFormat("HTML Format"),
        Rtf = RegisterClipboardFormat("Rich Text Format"), DropEffect = RegisterClipboardFormat("Preferred DropEffect"),
        Private = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"),
        NoHistory = RegisterClipboardFormat("CanIncludeInClipboardHistory"),
        Password = RegisterClipboardFormat("Clipboard Viewer Ignore"),
        PasswordHint = RegisterClipboardFormat("application/x-kde-passwordManagerHint");

    public static uint Sequence => GetClipboardSequenceNumber();

    public static (uint Sequence, ClipboardHistoryEntry? Item)? Read(IntPtr owner, uint expected, CancellationToken token)
    {
        if (!Open(owner, expected, token)) return null;
        try
        {
            var entry = IsPrivate() ? null : ReadOpenClipboard();
            return (Sequence, entry); // Delayed rendering can advance the sequence under this same lock.
        }
        finally { CloseClipboard(); }
    }

    private static bool IsPrivate() => Has(Private) || Has(Password) || Has(PasswordHint) ||
        (Has(NoHistory) && ReadFlag(NoHistory) is not 1);

    internal static string? ReadSnippetText(int limit)
    {
        if (!OpenClipboard(IntPtr.Zero)) return null;
        try
        {
            if (IsPrivate() || Has(FileDrop) || !Has(Unicode)) return null;
            var source = GetClipboardData(Unicode);
            nuint available = GlobalSize(source) / sizeof(char);
            if (available == 0) return null;
            IntPtr data = GlobalLock(source);
            if (data == IntPtr.Zero) return null;
            try
            {
                string contents = Marshal.PtrToStringUni(data, (int)Math.Min(available, (nuint)(limit + 1)))!;
                int end = contents.IndexOf('\0');
                return end is > 0 && end <= limit ? contents[..end] : null;
            }
            finally { GlobalUnlock(source); }
        }
        finally { CloseClipboard(); }
    }

    private static ClipboardHistoryEntry? ReadOpenClipboard()
    {
        int remaining = MaxItemBytes;
        if (Has(FileDrop))
        {
            if (Has(DropEffect) && ReadFlag(DropEffect) is not (1 or 5)) return null;
            IntPtr drop = GetClipboardData(FileDrop);
            var files = ReadBytes(FileDrop, 1024 * 1024, ref remaining);
            uint count = drop == IntPtr.Zero ? 0 : DragQueryFile(drop, uint.MaxValue, null, 0);
            if (files is null || count is 0 or > MaxPaths) return null;
            var paths = new string[count];
            for (uint i = 0; i < count; i++)
            {
                uint length = DragQueryFile(drop, i, null, 0);
                if (length is 0 or > 32767) return null;
                var path = new StringBuilder((int)length + 1);
                if (DragQueryFile(drop, i, path, (uint)path.Capacity) == 0) return null;
                paths[i] = path.ToString();
                if (!Path.IsPathFullyQualified(paths[i])) return null;
            }
            byte[] copy = [1, 0, 0, 0];
            ClipboardFormatBytes[] data = DropEffect == 0 ? [files] : [files, new(DropEffect, copy)];
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0]));
            return new ClipboardHistoryEntry(ClipboardItemKind.Files, name.Length == 0 ? "Copied files" : Preview(name),
                count == 1 ? "File or folder" : $"{count} files or folders", data, paths);
        }

        if (Has(Unicode))
        {
            var text = ReadBytes(Unicode, MaxTextBytes, ref remaining);
            if (text is null || text.Bytes.Length < 2) return null;
            string content = Encoding.Unicode.GetString(text.Bytes);
            int end = content.IndexOf('\0');
            if (end < 1) return null;
            content = content[..end];
            string title = Preview(content);
            var formats = new List<ClipboardFormatBytes> { text with { Bytes = text.Bytes[..((end + 1) * 2)] } };
            foreach (uint id in new[] { Html, Rtf })
                if (Has(id) && ReadBytes(id, MaxTextBytes, ref remaining) is { } rich) formats.Add(rich);
            return new ClipboardHistoryEntry(ClipboardItemKind.Text, title.Length == 0 ? "Whitespace" : title, "Text", formats.ToArray());
        }

        if (!Has(Png) && !Has(DibV5) && !Has(Dib)) return null;
        var images = new List<ClipboardFormatBytes>();
        foreach (uint id in new[] { Png, DibV5, Dib })
            if (Has(id) && ReadBytes(id, MaxItemBytes, ref remaining) is { } image) images.Add(image);
        return images.Count == 0 ? null : new ClipboardHistoryEntry(ClipboardItemKind.Image,
            "Copied image", ImageSize(images[0]) ?? "Image", images.ToArray());
    }

    private static string? ImageSize(ClipboardFormatBytes format)
    {
        var bytes = format.Bytes.AsSpan();
        int width, height;
        if (format.Id == Png && bytes.Length >= 24 && bytes[12..16].SequenceEqual("IHDR"u8))
        {
            width = BinaryPrimitives.ReadInt32BigEndian(bytes[16..]);
            height = BinaryPrimitives.ReadInt32BigEndian(bytes[20..]);
        }
        else if (format.Id != Png && bytes.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(bytes) >= 40)
        {
            width = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
            height = BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);
        }
        else return null;
        return width > 0 && height != 0 ? $"{width} × {Math.Abs((long)height)}" : null;
    }

    private static string Preview(string text)
    {
        var preview = new StringBuilder(72);
        bool whitespace = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune)) { whitespace = preview.Length > 0; continue; }
            if (preview.Length >= 72) { preview.Append('…'); break; }
            if (whitespace) preview.Append(' ');
            whitespace = false;
            preview.Append(rune);
        }
        return preview.ToString();
    }

    public static (ClipboardRestore Result, uint Sequence) Restore(IntPtr owner, ClipboardHistoryEntry item, uint expected, CancellationToken token)
    {
        if (item.Paths is { } paths)
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                if (!File.Exists(path) && !Directory.Exists(path)) return (ClipboardRestore.MissingFiles, 0);
            }
        var allocated = new List<(uint Format, IntPtr Handle)>();
        try
        {
            if (Private == 0) return (ClipboardRestore.Unavailable, 0);
            foreach (var data in item.Formats.Prepend(new ClipboardFormatBytes(Private, [1, 0, 0, 0])))
            {
                token.ThrowIfCancellationRequested();
                IntPtr handle = GlobalAlloc(2, (nuint)data.Bytes.Length);
                allocated.Add((data.Id, handle));
                IntPtr target = handle == IntPtr.Zero ? IntPtr.Zero : GlobalLock(handle);
                if (target == IntPtr.Zero) return (ClipboardRestore.Unavailable, 0);
                try { Marshal.Copy(data.Bytes, 0, target, data.Bytes.Length); }
                finally { GlobalUnlock(handle); }
            }
            if (!Open(owner, expected, token))
                return (Sequence == expected ? ClipboardRestore.Unavailable : ClipboardRestore.Changed, 0);
            bool complete = true;
            try
            {
                token.ThrowIfCancellationRequested();
                if (!EmptyClipboard()) return (ClipboardRestore.Unavailable, 0);
                for (int i = 0; i < allocated.Count; i++)
                {
                    var (format, handle) = allocated[i];
                    if (SetClipboardData(format, handle) == IntPtr.Zero) complete = false;
                    else allocated[i] = (format, IntPtr.Zero);
                }
            }
            finally { CloseClipboard(); }
            // Closing can add synthesized formats and advance the sequence of our own write.
            uint sequence = Sequence;
            return GetClipboardOwner() == owner
                ? (complete ? ClipboardRestore.Restored : ClipboardRestore.Unavailable, sequence)
                : (ClipboardRestore.Changed, 0);
        }
        finally
        {
            foreach (var (_, handle) in allocated)
                if (handle != IntPtr.Zero) GlobalFree(handle);
        }
    }

    private static bool Has(uint format) => format != 0 && IsClipboardFormatAvailable(format);

    private static int? ReadFlag(uint format)
    {
        IntPtr handle = GetClipboardData(format);
        if (handle == IntPtr.Zero || GlobalSize(handle) < 4) return null;
        IntPtr data = GlobalLock(handle);
        if (data == IntPtr.Zero) return null;
        try { return Marshal.ReadInt32(data); }
        finally { GlobalUnlock(handle); }
    }

    private static ClipboardFormatBytes? ReadBytes(uint format, int limit, ref int remaining)
    {
        IntPtr handle = GetClipboardData(format);
        if (handle == IntPtr.Zero) return null;
        nuint size = GlobalSize(handle);
        if (size == 0 || size > (nuint)Math.Min(limit, remaining)) return null;
        IntPtr data = GlobalLock(handle);
        if (data == IntPtr.Zero) return null;
        try
        {
            byte[] bytes = new byte[(int)size];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            remaining -= bytes.Length;
            return new ClipboardFormatBytes(format, bytes);
        }
        finally { GlobalUnlock(handle); }
    }

    private static bool Open(IntPtr owner, uint expected, CancellationToken token)
    {
        for (int i = 0; i < 6; i++)
        {
            token.ThrowIfCancellationRequested();
            if (expected == 0 || Sequence != expected) return false;
            if (OpenClipboard(owner))
            {
                if (Sequence == expected) return true;
                CloseClipboard();
                return false;
            }
            Thread.Sleep(25);
        }
        return false;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string format);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint DragQueryFile(IntPtr drop, uint file, StringBuilder? text, uint capacity);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, nuint bytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr memory);
}
