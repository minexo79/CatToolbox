namespace CatToolBox.Core.Photos;

public sealed record AnalysisSummary(IReadOnlyList<string> Unanalyzable, bool Cancelled);

/// <summary>
/// Scores the archived JPGs and keeps the result, so regrouping (another burst interval) costs nothing.
/// A unit without a JPG and a JPG that cannot be read are reported as unanalyzable; videos are not looked at.
/// </summary>
public sealed class PhotoAnalysisService(IPhotoRepository repository, ISharpnessScorer scorer, IMediaDateReader dates)
{
    /// <summary>Archived JPGs that were never analysed (the run was cancelled, or the app stopped).</summary>
    public async Task<IReadOnlyList<ArchivedUnit>> LeftoversAsync(PhotoSettings settings, CancellationToken ct = default)
    {
        var known = (await repository.PhotosAsync(ct)).Select(p => p.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paths = (await repository.ArchivedPathsAsync(ct))
            .Where(p => PhotoUnitBuilder.IsJpeg(p) && !known.Contains(p) && Archived(settings, p) && File.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return PhotoUnitBuilder.Build(paths, settings).Units.Select(u => new ArchivedUnit(u, dates.Read(u))).ToList();
    }

    public async Task<AnalysisSummary> AnalyzeAsync(IReadOnlyList<ArchivedUnit> units, IProgress<PhotoProgress>? progress = null,
        CancellationToken ct = default)
    {
        var unanalyzable = new List<string>();
        var cached = (await repository.PhotosAsync(CancellationToken.None)).ToDictionary(p => p.Path, StringComparer.OrdinalIgnoreCase);
        var photos = units.Where(u => !u.Unit.IsVideo).ToList();
        for (var i = 0; i < photos.Count; i++)
        {
            if (ct.IsCancellationRequested)
                return new AnalysisSummary(unanalyzable, true);

            var (unit, info) = photos[i];
            if (unit.Jpeg is not { } jpeg)
            {
                unanalyzable.Add(unit.Files[0].Path);
            }
            else
            {
                var file = new FileInfo(jpeg.Path);
                if (file.Exists)
                {
                    if (!cached.TryGetValue(jpeg.Path, out var record) || record.Length != file.Length || record.ModifiedUtc != file.LastWriteTimeUtc)
                    {
                        var score = scorer.Score(jpeg.Path);
                        record = new PhotoRecord
                        {
                            Path = jpeg.Path, Length = file.Length, ModifiedUtc = file.LastWriteTimeUtc,
                            CapturedLocal = info.Local, DateUncertain = info.Uncertain, Camera = info.Camera,
                            Sharpness = score, Unanalyzable = score is null,
                        };
                        await repository.UpsertPhotoAsync(record, CancellationToken.None);
                    }

                    if (record.Unanalyzable)
                        unanalyzable.Add(jpeg.Path);
                }
            }

            progress?.Report(new PhotoProgress(i + 1, photos.Count));
        }

        return new AnalysisSummary(unanalyzable, false);
    }

    /// <summary>The bursts still waiting for a decision. Nothing is scored here.</summary>
    /// <remarks>Only photos inside the output folder: an undone archive is back in staging and is not reviewed.</remarks>
    public async Task<IReadOnlyList<PhotoGroup>> GroupsAsync(PhotoSettings settings, CancellationToken ct = default) =>
        BurstGrouper.Group(
            (await repository.PhotosAsync(ct)).Where(p => p.ReviewBatch is null && Archived(settings, p.Path))
                .Select(p => new GroupInput(p.Path, p.CapturedLocal, p.DateUncertain, p.Camera, p.Sharpness, p.Mark == PhotoMark.Delete)),
            settings);

    // Inside the output folder and not already removed.
    private static bool Archived(PhotoSettings settings, string path) =>
        settings.OutputFolder != "" && PhotoFolders.Contains(settings.OutputFolder, path)
        && !PhotoFolders.Contains(Path.Combine(settings.OutputFolder, ArchivePlanner.RemovedFolder), path);
}
