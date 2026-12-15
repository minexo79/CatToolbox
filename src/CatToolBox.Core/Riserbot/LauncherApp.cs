using System.Text.RegularExpressions;

namespace CatToolBox.Core.Riserbot;

/// <summary>One quick-launch entry. Only Id, Name and Icon go to the Pi; the real Path stays on this PC.</summary>
public sealed partial record LauncherApp(string Id, string Name, string Icon, string Path, IReadOnlyList<string>? Args = null)
{
    public const int MaxApps = 24;

    public bool IsValid =>
        IdPattern().IsMatch(Id) && Name.Length is >= 1 and <= 24 && IconPattern().IsMatch(Icon) && !string.IsNullOrWhiteSpace(Path);

    /// <summary>A scheme://… address (scheme 2–32 characters); "C:\" is a drive, not a scheme.</summary>
    public static bool IsUri(string path) => UriPattern().IsMatch(path);

    /// <summary>True when the list can be saved: every entry valid, ids unique, at most 24.</summary>
    public static bool IsValidList(IReadOnlyList<LauncherApp> apps) =>
        apps.Count <= MaxApps && apps.All(a => a.IsValid) && apps.Select(a => a.Id).Distinct().Count() == apps.Count;

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,31}$")] private static partial Regex IdPattern();
    [GeneratedRegex("^[a-z0-9_-]{1,32}$")] private static partial Regex IconPattern();
    [GeneratedRegex(@"^[a-z][a-z0-9+.\-]{1,31}://")] private static partial Regex UriPattern();
}

/// <summary>The quick-launch list, kept in riserbot\launcher.json.</summary>
public interface ILauncherStore
{
    IReadOnlyList<LauncherApp> Apps { get; }
    event EventHandler? Changed;

    /// <summary>Replaces the list; false (nothing changes) when it is invalid.</summary>
    bool Save(IReadOnlyList<LauncherApp> apps);

    /// <summary>Adds the valid, new-id entries of a riserbot-desktop launcher.json; returns how many were added.</summary>
    int ImportFrom(string path);
}
