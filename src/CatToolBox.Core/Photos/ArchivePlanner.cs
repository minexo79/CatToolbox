namespace CatToolBox.Core.Photos;

public sealed record PlannedMove(string Source, string Target);

/// <summary><paramref name="Duplicate"/>: every file is already there with the same content, so nothing moves.</summary>
public sealed record ArchivePlan(IReadOnlyList<PlannedMove> Moves, bool Duplicate);

/// <summary>Decides where the files of a unit go. The folder names are fixed: they never follow the UI language.</summary>
public static class ArchivePlanner
{
    public const string PhotoFolder = "照片";
    public const string VideoFolder = "影片";
    public const string RemovedFolder = "_待刪除";

    public static string DateFolder(DateTime local) => local.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture);

    public static ArchivePlan Plan(PhotoUnit unit, CaptureInfo info, string outputRoot,
        Func<string, bool> exists, Func<string, string, bool> sameContent) =>
        PlanInto(unit, Path.Combine(outputRoot, DateFolder(info.Local), unit.IsVideo ? VideoFolder : PhotoFolder), exists, sameContent);

    /// <summary>
    /// Tries the own names, then _1, _2 …: all targets hold the same content → duplicate; the base name is free → take them.
    /// Free means no file at all carries it: sharing a name would make two shots one unit, removed together.
    /// The suffix goes on every file, so a unit never splits up.
    /// </summary>
    public static ArchivePlan PlanInto(PhotoUnit unit, string targetDirectory,
        Func<string, bool> exists, Func<string, string, bool> sameContent)
    {
        var present = Directory.Exists(targetDirectory) ? Directory.GetFiles(targetDirectory) : [];
        for (var n = 0; ; n++)
        {
            var moves = unit.Files
                .Select(f => new PlannedMove(f.Path, Path.Combine(targetDirectory, Suffixed(Path.GetFileName(f.Path), n))))
                .ToList();
            if (moves.All(m => exists(m.Target) && sameContent(m.Source, m.Target)))
                return new ArchivePlan([], true);
            if (!moves.Any(m => exists(m.Target)) && !moves.Any(m => present.Any(f => SameStem(f, m.Target))))
                return new ArchivePlan(moves, false);
        }
    }

    // "IMG_1.xmp" and "IMG_1.CR2.xmp" both use the name IMG_1.
    private static bool SameStem(string present, string target) =>
        Stems(present).Intersect(Stems(target), StringComparer.OrdinalIgnoreCase).Any();

    private static IEnumerable<string> Stems(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        yield return stem;
        if (Path.GetExtension(path).Equals(".xmp", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(stem).Length is > 1 and <= 6)
            yield return Path.GetFileNameWithoutExtension(stem);
    }

    // IMG_1.CR2.xmp → IMG_1_1.CR2.xmp: the suffix goes on the base name, before every extension it carries.
    private static string Suffixed(string fileName, int n)
    {
        if (n == 0)
            return fileName;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        if (extension.Equals(".xmp", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(stem).Length is > 1 and <= 6)
        {
            extension = Path.GetExtension(stem) + extension;
            stem = Path.GetFileNameWithoutExtension(stem);
        }

        return $"{stem}_{n}{extension}";
    }
}
