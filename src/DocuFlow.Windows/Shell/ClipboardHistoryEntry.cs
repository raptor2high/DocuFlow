namespace DocuFlow.Windows.Shell;

public enum ClipboardItemKind { Text, Image, Files }

public sealed class ClipboardHistoryEntry
{
    internal ClipboardHistoryEntry(ClipboardItemKind kind, string title, string detail, ClipboardFormatBytes[] formats, string[]? paths = null)
    {
        Kind = kind;
        Title = title;
        Detail = detail;
        Formats = formats;
        Paths = paths;
        Bytes = formats.Sum(format => format.Bytes.Length);
    }

    public ClipboardItemKind Kind { get; }
    public string Title { get; }
    public string Detail { get; }
    public string? FirstPath => Paths?.FirstOrDefault();
    internal ClipboardFormatBytes[] Formats { get; }
    internal string[]? Paths { get; }
    internal int Bytes { get; }

    internal bool Matches(ClipboardHistoryEntry other) => Kind == other.Kind &&
        (Paths is { } paths && other.Paths is { } otherPaths
            ? paths.SequenceEqual(otherPaths, StringComparer.OrdinalIgnoreCase)
            : Formats.Length == other.Formats.Length && Formats.Zip(other.Formats, (left, right) =>
                left.Id == right.Id && left.Bytes.AsSpan().SequenceEqual(right.Bytes)).All(same => same));
}

internal sealed record ClipboardFormatBytes(uint Id, byte[] Bytes);

public enum ClipboardRestore { Restored, Changed, MissingFiles, Unavailable, Cancelled }
