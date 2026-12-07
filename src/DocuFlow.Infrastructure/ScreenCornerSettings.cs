namespace DocuFlow.Infrastructure;

public enum ScreenCorner { TopLeft, TopRight, BottomLeft, BottomRight }
public enum CornerAction { Nothing, OneDrive, RemovableDrive, Folder, Print, Share }

public sealed record CornerAssignment(CornerAction Action, string? Folder = null, bool Move = false)
{
    public static CornerAssignment DefaultFor(ScreenCorner corner) => new(corner switch
    {
        ScreenCorner.TopLeft => CornerAction.RemovableDrive,
        ScreenCorner.TopRight => CornerAction.OneDrive,
        _ => CornerAction.Nothing,
    });

    internal CornerAssignment Normalize()
    {
        if (!Enum.IsDefined(Action)) return new(CornerAction.Nothing);
        if (Action != CornerAction.Folder) return new(Action);
        if (Folder is null || !Path.IsPathFullyQualified(Folder) || Folder.StartsWith(@"\\.\", StringComparison.Ordinal))
            return new(CornerAction.Nothing);
        try { return this with { Folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder)) }; }
        catch (ArgumentException) { return new(CornerAction.Nothing); }
    }
}

public sealed record CornerLaunchTarget(string Name, string Target, bool IsFolder = false, bool IsAppId = false)
{
    public static CornerLaunchTarget Default => new("Notepad", Path.Combine(Environment.SystemDirectory, "notepad.exe"));

    public CornerLaunchTarget? Normalize()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 200 || string.IsNullOrWhiteSpace(Target)) return null;
        if (IsAppId)
            return !IsFolder && Target[0] != '.' && Target.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-' or '!')
                ? this : null;
        if (!Path.IsPathFullyQualified(Target) || Target.StartsWith(@"\\.\", StringComparison.Ordinal)) return null;
        try
        {
            string path = Path.GetFullPath(Target);
            string ext = Path.GetExtension(path);
            if (!IsFolder && !ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            return this with { Target = Path.TrimEndingDirectorySeparator(path) };
        }
        catch (ArgumentException) { return null; }
    }
}
