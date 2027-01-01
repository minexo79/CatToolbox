namespace CatToolBox.Core.Photos;

/// <summary><paramref name="Ready"/> can be moved; <paramref name="Busy"/> is still being written or is open elsewhere.</summary>
public sealed record ScanResult(IReadOnlyList<string> Ready, IReadOnlyList<string> Busy);

public interface IStagingScanner
{
    Task<ScanResult> ScanAsync(string folder, CancellationToken ct = default);

    /// <summary>The files in the folder, without checking whether they can be moved yet.</summary>
    IReadOnlyList<string> List(string folder);

    /// <summary>Copies dropped files and folders into staging; the originals stay.</summary>
    Task ImportAsync(IReadOnlyList<string> paths, PhotoSettings settings, CancellationToken ct = default);

    /// <summary>False when moving these files into the folder needs more room than its drive has.</summary>
    bool HasRoomFor(IReadOnlyList<string> sources, string targetFolder);
}

public sealed record PhotoProgress(int Done, int Total);

/// <summary>A unit at its new place, with when it was taken.</summary>
public sealed record ArchivedUnit(PhotoUnit Unit, CaptureInfo Info);

public sealed record ArchiveSummary
{
    public Guid BatchId { get; init; }
    public string? ErrorKey { get; init; }
    public bool Cancelled { get; init; }
    public IReadOnlyList<ArchivedUnit> Units { get; init; } = [];
    public IReadOnlyList<string> Duplicates { get; init; } = [];
    public IReadOnlyList<string> Unrecognized { get; init; } = [];
    public IReadOnlyList<string> Busy { get; init; } = [];
    public IReadOnlyList<string> Failed { get; init; } = [];
    public int Moved => Units.Count;
}

public static class PhotoFolders
{
    public const string NotSetKey = "Photo.Error.FolderNotSet";
    public const string MissingKey = "Photo.Error.FolderMissing";
    public const string NestedKey = "Photo.Error.FolderNested";

    public const string StagingIsDriveKey = "Photo.Error.StagingIsDrive";

    /// <summary>The error key that forbids a run, or null. Both folders must exist, apart from each other.</summary>
    public static string? Check(PhotoSettings settings)
    {
        if (settings.StagingFolder == "" || settings.OutputFolder == "")
            return NotSetKey;
        if (!Usable(settings.StagingFolder) || !Usable(settings.OutputFolder))
            return MissingKey;
        // A whole drive as staging would sweep every picture on it into the archive.
        if (Path.GetPathRoot(settings.StagingFolder) is { } root && Full(root) == Full(settings.StagingFolder))
            return StagingIsDriveKey;
        return Contains(settings.StagingFolder, settings.OutputFolder) || Contains(settings.OutputFolder, settings.StagingFolder)
            ? NestedKey
            : null;
    }

    /// <summary>The same for work that only touches the output folder (removing).</summary>
    public static string? CheckOutput(PhotoSettings settings) =>
        settings.OutputFolder == "" ? NotSetKey : Usable(settings.OutputFolder) ? null : MissingKey;

    /// <summary>True when <paramref name="path"/> is the folder or lies inside it, links followed.</summary>
    public static bool Contains(string folder, string path) =>
        Full(Real(path)).StartsWith(Full(Real(folder)), StringComparison.OrdinalIgnoreCase);

    private static bool Usable(string folder) => Path.IsPathFullyQualified(folder) && Directory.Exists(folder);

    private static string Full(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
    }

    // A junction or link anywhere on the way would hide that two folders are the same place.
    private static string Real(string path)
    {
        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full);
        if (parent is null)
            return full;
        var here = Path.Combine(Real(parent), Path.GetFileName(full));
        try
        {
            var link = new DirectoryInfo(here);
            return link.Exists && link.LinkTarget is not null && link.ResolveLinkTarget(true) is { } target ? target.FullName : here;
        }
        catch (IOException)
        {
            return here;
        }
    }
}

/// <summary>
/// Archives the staging folder.
///
/// Flow: check the folders → scan → build units (a unit with a busy file waits) → check the free space → per unit:
/// date → plan the targets → move. A failed unit stays in staging and does not stop the others; cancelling takes
/// effect between units.
/// 掃描 → 組照片單位 → 檢查空間 → 逐一決定日期與目的地 → 搬移。
/// </summary>
public sealed class PhotoArchiveService(IStagingScanner scanner, IMediaDateReader dates, IMediaArchiver archiver)
{
    public const string NoSpaceKey = "Photo.Error.NoSpace";

    public async Task<ArchiveSummary> RunAsync(PhotoSettings settings, IProgress<PhotoProgress>? progress = null, CancellationToken ct = default)
    {
        if (PhotoFolders.Check(settings) is { } error)
            return new ArchiveSummary { ErrorKey = error };

        var units = new List<ArchivedUnit>();
        List<string> duplicates = [], failed = [];
        var batch = Guid.NewGuid();
        var summary = new ArchiveSummary { BatchId = batch };
        try
        {
            var scan = await scanner.ScanAsync(settings.StagingFolder, ct);
            var busy = scan.Busy.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var built = PhotoUnitBuilder.Build(scan.Ready.Concat(scan.Busy), settings);
            var ready = built.Units.Where(u => !u.Files.Any(f => busy.Contains(f.Path))).ToList();
            summary = summary with { Busy = scan.Busy, Unrecognized = built.Unrecognized };
            if (!scanner.HasRoomFor(ready.SelectMany(u => u.Files).Select(f => f.Path).ToList(), settings.OutputFolder))
                return summary with { ErrorKey = NoSpaceKey };

            for (var i = 0; i < ready.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var unit = ready[i];
                try
                {
                    var info = dates.Read(unit);
                    var plan = ArchivePlanner.Plan(unit, info, settings.OutputFolder, File.Exists, archiver.SameContent);
                    if (plan.Duplicate)
                    {
                        duplicates.AddRange(unit.Files.Select(f => f.Path));
                    }
                    else
                    {
                        var outcome = await archiver.MoveUnitAsync(batch, BatchKind.Archive, plan.Moves, ct);
                        if (outcome.Success)
                            units.Add(new ArchivedUnit(new PhotoUnit(unit.Files.Zip(plan.Moves, (f, m) => f with { Path = m.Target }).ToList()), info));
                        else
                            failed.Add(outcome.FailedPath!);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed.Add(unit.Files[0].Path);   // vanished or became unreadable since the scan
                }

                progress?.Report(new PhotoProgress(i + 1, ready.Count));
            }
        }
        catch (OperationCanceledException)
        {
            summary = summary with { Cancelled = true };
        }

        return summary with { Units = units, Duplicates = duplicates, Failed = failed };
    }
}
