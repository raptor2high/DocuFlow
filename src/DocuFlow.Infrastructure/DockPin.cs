namespace DocuFlow.Infrastructure;

public enum DockPinKind { App, Website, Folder }

public sealed record DockPin(Guid Id, DockPinKind Kind, string Name, string Target)
{
    public DockPin? Normalize()
    {
        string? name = Name?.Trim(), target = Target?.Trim();
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length > 80 ||
            string.IsNullOrWhiteSpace(target) || !Enum.IsDefined(Kind)) return null;

        if (Kind == DockPinKind.Website)
        {
            if (!Uri.TryCreate(target, UriKind.Absolute, out var url) ||
                url.Scheme is not ("https" or "http") || url.Host.Length == 0 || url.UserInfo.Length != 0) return null;
            return this with { Name = name, Target = url.AbsoluteUri };
        }

        if (!Path.IsPathFullyQualified(target) || target.StartsWith(@"\\.\", StringComparison.Ordinal)) return null;
        try
        {
            string path = Path.GetFullPath(target);
            if (Kind == DockPinKind.App && !new[] { ".exe", ".lnk" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                return null;
            if (Kind == DockPinKind.Folder) path = Path.TrimEndingDirectorySeparator(path);
            return this with { Name = name, Target = path };
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    public bool SameTarget(DockPin other) => Kind == other.Kind &&
        string.Equals(Target, other.Target, Kind == DockPinKind.Website ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
