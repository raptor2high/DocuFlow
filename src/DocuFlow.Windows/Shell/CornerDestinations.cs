namespace DocuFlow.Windows.Shell;

public static class CornerDestinations
{
    public static string? OneDriveFolder() =>
        new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
            .Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(path => Path.IsPathFullyQualified(path ?? "") && Directory.Exists(path));

    public static bool IsReadyRemovable(DriveInfo drive)
    {
        try { return drive.DriveType == DriveType.Removable && drive.IsReady; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
