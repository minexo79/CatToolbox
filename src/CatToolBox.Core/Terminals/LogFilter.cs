namespace CatToolBox.Core.Terminals;

/// <summary>Keyword filter for the monitor view. Affects display only, never saved data.</summary>
public static class LogFilter
{
    public static bool Matches(string line, string? keyword) =>
        string.IsNullOrEmpty(keyword) || line.Contains(keyword, StringComparison.OrdinalIgnoreCase);
}
