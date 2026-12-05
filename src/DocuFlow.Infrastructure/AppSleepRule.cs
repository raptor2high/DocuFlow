using System.Text.Json.Serialization;

namespace DocuFlow.Infrastructure;

public sealed record AppSleepRule(string Name, string Executable, string? PackageId = null)
{
    [JsonIgnore]
    public string Identity => PackageId ?? Executable;

    internal AppSleepRule? Normalize()
    {
        if (string.IsNullOrWhiteSpace(Executable) || !Path.IsPathFullyQualified(Executable) ||
            !string.Equals(Path.GetExtension(Executable), ".exe", StringComparison.OrdinalIgnoreCase)) return null;
        string executable;
        try { executable = Path.GetFullPath(Executable); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return null; }
        string? package = string.IsNullOrWhiteSpace(PackageId) ? null : PackageId.Trim();
        string name = string.IsNullOrWhiteSpace(Name) ? Path.GetFileNameWithoutExtension(executable) : Name.Trim();
        return this with { Name = name, Executable = executable, PackageId = package };
    }
}
