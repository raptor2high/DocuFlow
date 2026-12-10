namespace DocuFlow.Infrastructure;

public enum DockPinKind { App, Website, Folder, Group }

public sealed record DockPin(Guid Id, DockPinKind Kind, string Name, string Target)
{
    public DockPin[]? Items { get; init; }
    public string? Browser { get; init; }
    public const string AppFolder = "shell:AppsFolder\\";
    public const int WheelCapacity = 8;

    public DockPin? Normalize(bool allowGroup = true)
    {
        string? name = Name?.Trim(), target = Target?.Trim();
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length > 80 ||
            !Enum.IsDefined(Kind)) return null;

        if (Kind == DockPinKind.Group)
        {
            if (!allowGroup) return null;
            var children = (Items ?? []).Select(item => item?.Normalize(allowGroup: false)).OfType<DockPin>()
                .DistinctBy(item => item.Id).ToArray();
            if (children.Length == 0) return null;
            return Name == name && Target == "" && Browser is null && Items is not null && Items.SequenceEqual(children)
                ? this : this with { Name = name, Target = "", Items = children, Browser = null };
        }
        if (string.IsNullOrWhiteSpace(target)) return null;

        if (Kind == DockPinKind.Website)
        {
            if (!Uri.TryCreate(target, UriKind.Absolute, out var url) ||
                url.Scheme is not ("https" or "http") || url.Host.Length == 0 || url.UserInfo.Length != 0) return null;
            string? browser = Browser is { } candidate && Path.IsPathFullyQualified(candidate) &&
                !candidate.StartsWith(@"\\.\", StringComparison.Ordinal) &&
                Path.GetExtension(candidate).Equals(".exe", StringComparison.OrdinalIgnoreCase) ? candidate : null;
            return this with { Name = name, Target = url.AbsoluteUri, Items = null, Browser = browser };
        }

        if (Kind == DockPinKind.App && target.StartsWith(AppFolder, StringComparison.OrdinalIgnoreCase))
        {
            var entry = new CornerLaunchTarget(name, target[AppFolder.Length..], IsAppId: true).Normalize();
            return entry is null ? null : this with { Name = name, Target = AppFolder + entry.Target, Items = null, Browser = null };
        }

        if (!Path.IsPathFullyQualified(target) || target.StartsWith(@"\\.\", StringComparison.Ordinal)) return null;
        try
        {
            string path = Path.GetFullPath(target);
            if (Kind == DockPinKind.App && !new[] { ".exe", ".lnk" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                return null;
            if (Kind == DockPinKind.Folder) path = Path.TrimEndingDirectorySeparator(path);
            return this with { Name = name, Target = path, Items = null, Browser = null };
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    public bool SameTarget(DockPin other) => Kind != DockPinKind.Group && Kind == other.Kind &&
        string.Equals(Target, other.Target, Kind == DockPinKind.Website ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
