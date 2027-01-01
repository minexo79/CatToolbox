namespace CatToolBox.Core.Photos;

public sealed record RemovalSummary(int Removed, IReadOnlyList<string> Failed, IReadOnlyList<string> Missing, string? ErrorKey = null);

/// <summary>
/// Carries out the review: the units the user confirmed move to <c>_待刪除\yyMMdd\照片</c>. Nothing is ever deleted.
/// Each photo is stamped with the batch as soon as it is settled, so it leaves the review and an undo can bring it
/// back. A unit that could not move, and a file that is missing, stay unsettled.
/// </summary>
public sealed class PhotoRemovalService(IPhotoRepository repository, IMediaArchiver archiver)
{
    /// <param name="settle">The photos of the bursts being decided.</param>
    /// <param name="delete">Exactly the ones the user saw listed for removal.</param>
    public async Task<RemovalSummary> ConfirmAsync(IReadOnlyList<string> settle, IReadOnlyCollection<string> delete,
        PhotoSettings settings, CancellationToken ct = default)
    {
        // An unplugged or unset output folder must not look like "every photo is gone".
        if (PhotoFolders.CheckOutput(settings) is { } error)
            return new RemovalSummary(0, [], [], error);

        var photos = (await repository.PhotosAsync(ct)).ToDictionary(p => p.Path, StringComparer.OrdinalIgnoreCase);
        var doomed = delete.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var batch = Guid.NewGuid();
        var removed = 0;
        List<string> failed = [], missing = [];
        List<string> kept = [], leaving = [];
        foreach (var path in settle.Where(photos.ContainsKey))
            (!File.Exists(path) ? missing : doomed.Contains(path) ? leaving : kept).Add(path);
        await repository.SetReviewedAsync(kept, batch, CancellationToken.None);

        var unitOf = UnitFinder(settings);
        foreach (var path in leaving)
        {
            if (ct.IsCancellationRequested)
                break;

            // The whole unit: everything beside the JPG with the same name.
            if (unitOf(path) is not { } unit)
            {
                failed.Add(path);
                continue;
            }

            var target = Path.Combine(settings.OutputFolder, ArchivePlanner.RemovedFolder,
                ArchivePlanner.DateFolder(photos[path].CapturedLocal), ArchivePlanner.PhotoFolder);
            // Never "already there": a removal that moves nothing would not be a removal.
            var plan = ArchivePlanner.PlanInto(unit, target, File.Exists, (_, _) => false);
            var outcome = await archiver.MoveUnitAsync(batch, BatchKind.Remove, plan.Moves, CancellationToken.None);
            if (!outcome.Success)
            {
                failed.Add(path);
                continue;
            }

            removed++;
            await repository.SetReviewedAsync(
                [plan.Moves.Single(m => string.Equals(m.Source, path, StringComparison.OrdinalIgnoreCase)).Target],
                batch, CancellationToken.None);
        }

        return new RemovalSummary(removed, failed, missing);
    }

    /// <summary>
    /// Finds the unit a photo belongs to now; null when it cannot be told (its type is no longer listed). Each folder is
    /// read once, so a finder serves one pass over the photos.
    /// </summary>
    public static Func<string, PhotoUnit?> UnitFinder(PhotoSettings settings)
    {
        var folders = new Dictionary<string, Dictionary<string, PhotoUnit>>(StringComparer.OrdinalIgnoreCase);
        return path =>
        {
            if (Path.GetDirectoryName(path) is not { } folder || !Directory.Exists(folder))
                return null;
            if (!folders.TryGetValue(folder, out var units))
            {
                folders[folder] = units = PhotoUnitBuilder.Build(Directory.GetFiles(folder), settings).Units
                    .SelectMany(u => u.Files, (unit, file) => (file.Path, unit))
                    .ToDictionary(x => x.Path, x => x.unit, StringComparer.OrdinalIgnoreCase);
            }

            return units.GetValueOrDefault(path);
        };
    }

    /// <summary>Puts the files of the last removal back and opens its review again.</summary>
    public async Task<IReadOnlyList<MoveOutcome>> UndoLastAsync(CancellationToken ct = default)
    {
        if (await repository.LastBatchAsync(BatchKind.Remove, ct) is not { } batch)
            return [];

        var outcomes = await archiver.UndoBatchAsync(batch, ct);
        await repository.ClearReviewedAsync(batch, CancellationToken.None);
        return outcomes;
    }
}
