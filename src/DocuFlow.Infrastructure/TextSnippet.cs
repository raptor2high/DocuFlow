using System.Globalization;
using System.Text.RegularExpressions;

namespace DocuFlow.Infrastructure;

public sealed record TextSnippet(string Shortcut, string Replacement)
{
    public const int ShortcutLimit = 32;
    public const int TextLimit = 4096;
    private static readonly Regex Fields = new(@"\{(date|time|day|clipboard)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsShortcut(string shortcut) => shortcut.Length is >= 1 and <= ShortcutLimit &&
        shortcut.All(c => c is >= '!' and <= '~');

    public TextSnippet? Normalize()
    {
        string key = Shortcut?.Trim() ?? "";
        string body = Replacement?.ReplaceLineEndings("\n") ?? "";
        return IsShortcut(key) && body.Length <= TextLimit && !string.IsNullOrWhiteSpace(body) &&
            body.All(c => c is '\n' or '\t' || !char.IsControl(c)) ? new(key, body) : null;
    }

    public static TextSnippet? Match(IReadOnlyList<TextSnippet> snippets, string beforeCaret)
    {
        TextSnippet? best = null;
        foreach (var snippet in snippets)
        {
            int start = beforeCaret.Length - snippet.Shortcut.Length;
            if (start < 0 || snippet.Shortcut.Length <= (best?.Shortcut.Length ?? 0) ||
                !beforeCaret.EndsWith(snippet.Shortcut, StringComparison.OrdinalIgnoreCase)) continue;
            // A shortcut inside an ordinary word would catch normal typing (for example `omw` in `fromwhere`).
            if (start == 0 || !char.IsLetterOrDigit(beforeCaret[start - 1]) && beforeCaret[start - 1] != '_') best = snippet;
        }
        return best;
    }

    public string? Expand(DateTime now, Func<string?> clipboard)
    {
        string? copied = null;
        bool clipboardRead = false;
        string result = Fields.Replace(Replacement, field => field.Groups[1].Value.ToLowerInvariant() switch
        {
            "date" => now.ToString("D", CultureInfo.CurrentCulture),
            "time" => now.ToString("t", CultureInfo.CurrentCulture),
            "day" => now.ToString("dddd", CultureInfo.CurrentCulture),
            _ => ReadClipboard(),
        });
        return clipboardRead && string.IsNullOrEmpty(copied) || result.Length > TextLimit ? null : result;

        string ReadClipboard()
        {
            if (!clipboardRead) copied = clipboard()?.ReplaceLineEndings("\n");
            clipboardRead = true;
            return copied ?? "";
        }
    }
}
