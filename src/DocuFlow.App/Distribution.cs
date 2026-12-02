namespace DocuFlow.App;

internal static class Distribution
{
    private static string? Read(string key) => AppContext.GetData("DocuFlow." + key) as string;

    private static string? Identifier(string key, string punctuation = "")
    {
        string? value = Read(key);
        return !string.IsNullOrEmpty(value) && value.All(c => char.IsAsciiLetterOrDigit(c) || punctuation.Contains(c))
            ? value
            : null;
    }

    private static string? WebUrl(string key) =>
        Uri.TryCreate(Read(key), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;

    public static string? SupportUrl { get; } = WebUrl("SupportUrl");
    public static string? UpgradeUrl { get; } = WebUrl("UpgradeUrl");
    public static string? GitHubOwner { get; } = Identifier("GitHubOwner", "-");
    public static string? GitHubRepository { get; } = Identifier("GitHubRepository", "._-");
    public static string? StoreProductId { get; } = Identifier("StoreProductId");
    public static string? StorePackageFamily { get; } = Identifier("StorePackageFamily", "._-");

    public static string? GitHubPage => GitHubOwner is { } owner && GitHubRepository is { } repository
        ? $"https://github.com/{owner}/{repository}"
        : null;
}
