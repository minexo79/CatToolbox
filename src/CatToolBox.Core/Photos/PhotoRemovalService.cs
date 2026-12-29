namespace CatToolBox.Core.Photos;

public sealed record RemovalSummary(int Removed, IReadOnlyList<string> Failed, IReadOnlyList<string> Missing);

/// <summary>
/// Carries out the review: the units marked Delete move to <c>_待刪除\yyMMdd\照片</c>. Nothing is ever deleted.
/// Every reviewed photo is stamped with the batch, so it leaves the review and an undo can bring it back.
/// </summary>
public sealed class PhotoRemovalService(IPhotoRepository repository, IMediaArchiver archiver)
{
    public async Task<RemovalSummary> ConfirmAsync(IReadOnlyList<string> paths, PhotoSettings settings, CancellationToken ct = default)
    {
        var photos = (await repository.PhotosAsync(ct)).ToDictionary(p => p.Path, StringComparer.OrdinalIgnoreCase);
        var batch = Guid.NewGuid();
        var removed = 0;
        List<string> failed = [], missing = [], reviewed = [];
        foreach (var path in paths)
        {
            if (ct.IsCancellationRequested)
                break;
            if (!photos.TryGetValue(path, out var photo))
                continue;

            if (!File.Exists(path))
            {
                missing.Add(path);
                reviewed.Add(path);
            }
            else if (photo.Mark == PhotoMark.Keep)
            {
                reviewed.Add(path);
            }
            else
            {
                // The whole unit: everything beside the JPG with the same name.
                var unit = PhotoUnitBuilder.Build(Directory.GetFiles(Path.GetDirectoryName(path)!), settings).Units
                    .First(u => u.Files.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)));
                var target = Path.Combine(settings.OutputFolder, ArchivePlanner.RemovedFolder,
                    ArchivePlanner.DateFolder(photo.CapturedLocal), ArchivePlanner.PhotoFolder);
                // Never "already there": a removal that moves nothing would not be a removal.
                var plan = ArchivePlanner.PlanInto(unit, target, File.Exists, (_, _) => false);
                var outcome = await archiver.MoveUnitAsync(batch, BatchKind.Remove, plan.Moves, CancellationToken.None);
                if (outcome.Success)
                {
                    removed++;
                    reviewed.Add(plan.Moves.Single(m => string.Equals(m.Source, path, StringComparison.OrdinalIgnoreCase)).Target);
                }
                else
                {
                    failed.Add(path);
                }
            }
        }

        await repository.SetReviewedAsync(reviewed, batch, CancellationToken.None);
        return new RemovalSummary(removed, failed, missing);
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
