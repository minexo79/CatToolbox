namespace CatToolBox.Core.Updates;

/// <summary>The newest published release: its tag (<c>v0.3.2</c>) and the web page to download it from.</summary>
public sealed record ReleaseInfo(string Version, string Url);

/// <summary>The release source could not be asked or did not answer sensibly (offline, rate limited, not JSON).</summary>
public sealed class ReleaseSourceException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Where the newest release comes from (GitHub in the app).</summary>
public interface IReleaseSource
{
    /// <summary>The newest release, or null when none has been published. Throws <see cref="ReleaseSourceException"/> when it cannot tell.</summary>
    Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct);
}

public enum UpdateStatus { UpToDate, Available, Failed }

public sealed record UpdateResult(UpdateStatus Status, ReleaseInfo? Release = null);

/// <summary>Reads and compares release versions such as <c>v0.3.2</c> or <c>0.3.0+abc1234</c> (the build hash and a suffix after <c>-</c> are ignored).</summary>
public static class ReleaseVersion
{
    public static bool TryParse(string? text, out Version version)
    {
        version = new Version();
        var s = text?.Trim() ?? "";
        if (s.StartsWith('v') || s.StartsWith('V'))
            s = s[1..];
        var end = s.IndexOfAny(['+', '-']);
        if (end >= 0)
            s = s[..end];
        if (s.Length == 0 || s.Count(c => c == '.') > 2 || !Version.TryParse(s.Contains('.') ? s : s + ".0", out var parsed))
            return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0));
        return true;
    }

    /// <summary>True when <paramref name="latest"/> is a higher version than <paramref name="current"/>; false when either cannot be read.</summary>
    public static bool IsNewer(string latest, string current) =>
        TryParse(latest, out var l) && TryParse(current, out var c) && (l > c || l == c && IsCandidate(current) && !IsCandidate(latest));

    // "0.5.0-rc1" comes before "0.5.0"; the build hash after "+" does not count.
    private static bool IsCandidate(string text) => text.Split('+')[0].Contains('-');
}

/// <summary>Asks the source for the newest release and says whether it is newer than the running version. Never throws.</summary>
public sealed class UpdateCheckService(IReleaseSource source, string currentVersion)
{
    public async Task<UpdateResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            if (await source.GetLatestAsync(ct) is not { } release)
                return new(UpdateStatus.UpToDate);
            // A tag that is not a version cannot be compared: say so, instead of claiming the app is current.
            if (!ReleaseVersion.TryParse(release.Version, out _) || !ReleaseVersion.TryParse(currentVersion, out _))
                return new(UpdateStatus.Failed);
            return ReleaseVersion.IsNewer(release.Version, currentVersion) ? new(UpdateStatus.Available, release) : new(UpdateStatus.UpToDate);
        }
        catch (ReleaseSourceException)
        {
            return new(UpdateStatus.Failed);
        }
    }
}
