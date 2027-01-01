using CatToolBox.Core.Photos;

namespace CatToolBox.Infrastructure.Photos;

/// <summary>Reads the staging folder and copies dropped files into it.</summary>
public sealed class StagingScanner(TimeSpan? settle = null) : IStagingScanner
{
    private static readonly EnumerationOptions Everything = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    private readonly TimeSpan _settle = settle ?? TimeSpan.FromMilliseconds(500);

    public async Task<ScanResult> ScanAsync(string folder, CancellationToken ct = default)
    {
        var sizes = Files(folder).ToDictionary(path => path, Size);
        if (sizes.Count > 0)
            await Task.Delay(_settle, ct);   // one wait for all: a file still growing has another size now

        List<string> ready = [], busy = [];
        foreach (var (path, size) in sizes)
            (size is not null && size == Size(path) && CanOpenAlone(path) ? ready : busy).Add(path);
        return new ScanResult(ready, busy);
    }

    public IReadOnlyList<string> List(string folder) => Files(folder).ToList();

    public Task ImportAsync(IReadOnlyList<string> paths, PhotoSettings settings, CancellationToken ct = default) => Task.Run(() =>
    {
        // (source file, folder below staging): a dropped folder keeps its own name and layout
        var sources = new List<(string Path, string Folder)>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));
                sources.AddRange(Files(path).Select(f => (f, parent is null ? "" : Path.GetRelativePath(parent, Path.GetDirectoryName(f)!))));
            }
            else if (File.Exists(path))
            {
                sources.Add((path, ""));
            }
        }

        foreach (var group in sources.Where(s => !PhotoFolders.Contains(settings.StagingFolder, s.Path)).GroupBy(s => s.Folder))
        {
            var target = Path.GetFullPath(Path.Combine(settings.StagingFolder, group.Key));
            var built = PhotoUnitBuilder.Build(group.Select(s => s.Path), settings);
            var units = built.Units.Concat(built.Unrecognized.Select(p => new PhotoUnit([new UnitFile(p, MediaKind.Sidecar)])));
            foreach (var unit in units)
            {
                ct.ThrowIfCancellationRequested();
                var plan = ArchivePlanner.PlanInto(unit, target, File.Exists, MediaArchiver.AreSame);
                foreach (var move in plan.Moves)
                {
                    Directory.CreateDirectory(target);
                    MediaArchiver.Copy(move.Source, move.Target);
                }
            }
        }
    }, ct);

    public bool HasRoomFor(IReadOnlyList<string> sources, string targetFolder)
    {
        var target = Path.GetPathRoot(Path.GetFullPath(targetFolder))!;
        var needed = sources.Where(s => !string.Equals(Path.GetPathRoot(s), target, StringComparison.OrdinalIgnoreCase))
            .Sum(s => Size(s) ?? 0);
        if (needed == 0)
            return true;
        try
        {
            return new DriveInfo(target).AvailableFreeSpace > needed;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            return true;   // a network path: the copy itself reports a full disk
        }
    }

    private static IEnumerable<string> Files(string folder) =>
        Directory.EnumerateFiles(folder, "*", Everything)
            .Where(f => !f.EndsWith(MediaArchiver.PartialSuffix, StringComparison.OrdinalIgnoreCase));

    private static long? Size(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static bool CanOpenAlone(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
