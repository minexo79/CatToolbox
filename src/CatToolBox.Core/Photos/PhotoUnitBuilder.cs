namespace CatToolBox.Core.Photos;

public enum MediaKind
{
    /// <summary>A picture the app can show: jpg, png, tif.</summary>
    Photo,
    Raw,
    Video,
    Sidecar,
}

public sealed record UnitFile(string Path, MediaKind Kind);

/// <summary>Files that are archived, reviewed and removed together: one directory, one base name.</summary>
public sealed record PhotoUnit(IReadOnlyList<UnitFile> Files)
{
    /// <summary>The JPG of the unit, the only file that is ever analysed; null when there is none.</summary>
    public UnitFile? Jpeg => Files.FirstOrDefault(f => PhotoUnitBuilder.IsJpeg(f.Path));

    public bool IsVideo => Files.Any(f => f.Kind == MediaKind.Video);
}

public sealed record UnitBuildResult(IReadOnlyList<PhotoUnit> Units, IReadOnlyList<string> Unrecognized);

public static class PhotoUnitBuilder
{
    private const string SidecarExtension = "xmp";
    private static readonly string[] Pictures = ["jpg", "jpeg", "png", "tif", "tiff"];

    public static bool IsJpeg(string path) => Extension(path) is "jpg" or "jpeg";

    public static UnitBuildResult Build(IEnumerable<string> paths, PhotoSettings settings)
    {
        var photo = settings.PhotoExtensions.Split(' ').ToHashSet();
        var video = settings.VideoExtensions.Split(' ').ToHashSet();
        var photos = new Dictionary<string, List<UnitFile>>(StringComparer.OrdinalIgnoreCase);
        var videos = new Dictionary<string, List<UnitFile>>(StringComparer.OrdinalIgnoreCase);
        var sidecars = new List<string>();
        var unrecognized = new List<string>();

        foreach (var path in paths)
        {
            var extension = Extension(path);
            if (extension == SidecarExtension)
                sidecars.Add(path);
            else if (video.Contains(extension))
                Add(videos, Key(path), new UnitFile(path, MediaKind.Video));
            else if (photo.Contains(extension))
                Add(photos, Key(path), new UnitFile(path, Pictures.Contains(extension) ? MediaKind.Photo : MediaKind.Raw));
            else
                unrecognized.Add(path);
        }

        foreach (var path in sidecars)
        {
            // Both "IMG_1.xmp" and "IMG_1.CR2.xmp" belong to IMG_1.
            var key = Key(path);
            var inner = Path.GetExtension(Path.GetFileNameWithoutExtension(path)).TrimStart('.').ToLowerInvariant();
            if (photo.Contains(inner) || video.Contains(inner))
                key = Key(key);

            if (photos.TryGetValue(key, out var files) || videos.TryGetValue(key, out files))
                files.Add(new UnitFile(path, MediaKind.Sidecar));
            else
                unrecognized.Add(path);
        }

        var units = photos.Values.Concat(videos.Values).Select(files => new PhotoUnit(files)).ToList();
        return new UnitBuildResult(units, unrecognized);
    }

    private static void Add(Dictionary<string, List<UnitFile>> map, string key, UnitFile file)
    {
        if (!map.TryGetValue(key, out var files))
            map[key] = files = [];
        files.Add(file);
    }

    private static string Extension(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

    // Directory + name without its (last) extension.
    private static string Key(string path) =>
        Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path));
}
