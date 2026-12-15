namespace CatToolBox.Core.Apify;

/// <summary>Case-insensitive keyword match; any exclude word rejects the text. 關鍵字比對（不分大小寫）。</summary>
public sealed class KeywordMatcher(IEnumerable<string> keywords, IEnumerable<string> excludes)
{
    private readonly IReadOnlyList<string> _keywords = Clean(keywords);
    private readonly IReadOnlyList<string> _excludes = Clean(excludes);

    /// <summary>The keyword that matched, or null.</summary>
    public string? FindMatch(string text)
    {
        if (string.IsNullOrEmpty(text) || _excludes.Any(e => text.Contains(e, StringComparison.OrdinalIgnoreCase)))
            return null;
        return _keywords.FirstOrDefault(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Trimmed, non-empty, distinct.</summary>
    public static IReadOnlyList<string> Clean(IEnumerable<string>? source) =>
        (source ?? []).Select(s => s?.Trim() ?? "").Where(s => s.Length > 0).Distinct().ToList();
}
