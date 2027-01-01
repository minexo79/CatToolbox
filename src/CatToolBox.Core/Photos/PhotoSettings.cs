namespace CatToolBox.Core.Photos;

/// <summary>Settings of the photo organizer (the <c>Photos</c> section of settings.json).</summary>
public sealed record PhotoSettings
{
    private const string DefaultPhotoExtensions = "jpg jpeg png tif tiff dng arw cr2 cr3 nef raf orf rw2";
    private const string DefaultVideoExtensions = "mp4 mov avi mkv mts m2ts";

    /// <summary>Where new files wait to be archived; empty until the user picks it.</summary>
    public string StagingFolder { get; init; } = "";

    /// <summary>Root of the dated folders; empty until the user picks it.</summary>
    public string OutputFolder { get; init; } = "";

    /// <summary>Two shots of one camera no further apart than this belong to the same burst.</summary>
    public int BurstSeconds { get; init; } = 2;

    /// <summary>A shot of a burst scoring below this share of the sharpest one is marked possibly blurry.</summary>
    public int BlurRatioPercent { get; init; } = 40;

    /// <summary>Space-separated, lower case, without dots.</summary>
    public string PhotoExtensions { get; init; } = DefaultPhotoExtensions;

    public string VideoExtensions { get; init; } = DefaultVideoExtensions;

    public PhotoSettings Normalize() => this with
    {
        StagingFolder = Folder(StagingFolder),
        OutputFolder = Folder(OutputFolder),
        BurstSeconds = Math.Clamp(BurstSeconds, 1, 60),
        BlurRatioPercent = Math.Clamp(BlurRatioPercent, 1, 99),
        PhotoExtensions = Clean(PhotoExtensions, DefaultPhotoExtensions),
        VideoExtensions = Clean(VideoExtensions, DefaultVideoExtensions),
    };

    // "D:/photos" and "D:\\photos\\" are the same folder; a relative path is left as typed and refused by the checks.
    private static string Folder(string? path)
    {
        var text = (path ?? "").Trim();
        return Path.IsPathFullyQualified(text) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(text)) : text;
    }

    private static string Clean(string? list, string fallback)
    {
        var items = (list ?? "").Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim().TrimStart('.').ToLowerInvariant())
            .Where(x => x.Length > 0)
            .Distinct()
            .ToList();
        return items.Count == 0 ? fallback : string.Join(' ', items);
    }
}
