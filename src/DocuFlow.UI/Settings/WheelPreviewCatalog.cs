using DocuFlow.Core;

namespace DocuFlow.UI.Settings;

/// <summary>Fills the Settings preview with planned slices. Only entries from the live catalog can be saved.</summary>
internal static class WheelPreviewCatalog
{
    private sealed record Slice(string Label, string? Glyph = null, bool Submenu = false);
    private sealed record FileType(string Title, string Glyph, string[] Formats, Slice[] Tools, bool Print = false);

    private static readonly Slice Metadata = new("Metadata", "\uE8EC", true);
    private static readonly Slice Audiobook = new("Audiobook", "\uE8D6");
    private static readonly Slice GetImages = new("Get images", "\uE91B");
    private static readonly Slice Trim = new("Trim", "\uE78A");
    private static readonly Slice Compress = new("Compress", "\uE73F", true);
    private static readonly Slice ToText = new("To text", "\uE8D2");
    private static readonly Slice FindBpm = new("Find the BPM", "\uE8D6");

    private static readonly FileType[] FileTypes =
    [
        new("Photos", "\uEB9F", ["PNG", "JPG", "WEBP", "BMP", "TIFF", "GIF", "JFIF", "PDF", "More"],
        [
            new("Edit", "\uE70F"), new("Upscale", "\uE740", true), new("Background", "\uE91B", true),
            new("Colour", "\uE790"), new("Blur", "\uED1A"), new("Read QR", "\uED14"), new("Watermark", "\uE8D2"),
            Compress, new("Social", "\uE72D", true), new("Design", "\uF0E2", true), new("Resize", "\uE740", true),
            new("Rotate & flip", "\uE7AD", true), new("Grayscale", "\uE790"), new("Combine to PDF", "\uE8A5"),
            new("Copy text", "\uE8C1"), Metadata, new("Filters", "\uE790", true),
        ], Print: true),
        new("Video", "\uE714", ["WMV", "GIF", "MP3", "M4A", "WAV", "WMA", "FLAC", "OGG"],
        [
            Trim, Compress, ToText, new("Subtitles", "\uED1E"), new("Remove audio", "\uE74F"),
            new("Reel", "\uE8FD"), new("2× speed", "\uEB9D"), new("Snapshot", "\uE722"),
            new("Join", "\uE71B"), FindBpm, new("Rotate", "\uE7AD", true), Metadata,
        ]),
        new("Audio", "\uE8D6", ["M4A", "WAV", "WMA", "FLAC", "OGG"],
        [Trim, Compress, new("Normalize", "\uE767"), ToText, new("Channels", "\uE995", true), FindBpm, Metadata]),
        new("PDF", "\uE8A5", ["PNG", "DOCX", "JPG"],
        [
            new("Merge", "\uE8C8"), new("Compress", "\uE73F"), new("Compress to", Submenu: true),
            new("Split", "\uE8F4"), new("Rotate pages", "\uE7AD", true), new("Edit pages", "\uE70F"),
            new("Sign", "\uED63"), new("More", "\uE712", true), Metadata, GetImages, Audiobook, new("Night mode", "\uE708"),
        ], Print: true),
        new("Documents", "\uE8A5", ["PDF", "PDF", "DOCX", "XLSX", "PPTX", "SVG", "PNG", "JPG", "WEBP", "TIFF", "BMP"],
            [Metadata, GetImages, Audiobook]),
        new("Archives", "\uE7B8", [], [new("Extract", "\uE8B7"), Metadata]),
        new("Any file", "\uE7C3", [], [Metadata, Audiobook]),
    ];

    private static readonly Slice[] Actions =
    [
        new("Open", "\uE838", true), new("Rename", "\uE8AC"), new("Copy to", "\uE8C8", true),
        new("Move to", "\uE8DE", true), new("Float", "\uE718"), new("Share", "\uE72D", true),
        new("Zip", "\uE7B8"), new("Lock", "\uE72E"), new("Colour tag", "\uE8EC", true), new("Snooze", "\uE823", true),
    ];

    public static IReadOnlyList<WheelCategory> Build(IReadOnlyList<WheelCategory> live)
    {
        var categories = new List<WheelCategory>();
        foreach (var type in FileTypes)
        {
            var current = live.FirstOrDefault(category => category.Title == type.Title);
            var actions = Actions.ToList();
            if (type.Print) actions.Insert(8, new("Print", "\uE749"));
            var sections = new List<WheelModeSection>();
            AddMode(OperationMode.Convert, type.Formats.Select(label => label == "More" ? new Slice(label, "\uE712", true) : new Slice(label)));
            AddMode(OperationMode.Tools, type.Tools);
            AddMode(OperationMode.Actions, actions);
            categories.Add(new(type.Title, current?.Glyph ?? type.Glyph, sections));

            void AddMode(OperationMode mode, IEnumerable<Slice> plan)
            {
                var remaining = current?.Modes.FirstOrDefault(section => section.Mode == mode)?.Entries.ToList() ?? [];
                var entries = new List<WheelEntry>();
                foreach (var slice in plan)
                {
                    int match = remaining.FindIndex(entry => string.Equals(entry.Choice.Label, slice.Label, StringComparison.OrdinalIgnoreCase));
                    if (match >= 0)
                    {
                        entries.Add(remaining[match]);
                        remaining.RemoveAt(match);
                    }
                    else
                    {
                        // This key is local to Settings. It must never reach wheel preferences or the operation registry.
                        entries.Add(new(new WheelChoice($"preview:{type.Title}:{mode}:{entries.Count}", slice.Label, slice.Glyph),
                            [], IsPlanned: true, HasPlannedSubmenu: slice.Submenu));
                    }
                }
                entries.AddRange(remaining);
                if (entries.Count > 0) sections.Add(new(mode, entries));
            }
        }
        categories.AddRange(live.Where(category => !FileTypes.Any(type => type.Title == category.Title)));
        return categories;
    }
}
