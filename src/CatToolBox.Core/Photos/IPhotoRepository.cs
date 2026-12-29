namespace CatToolBox.Core.Photos;

public interface IPhotoRepository
{
    Task AddMovesAsync(IReadOnlyList<MoveRecord> moves, CancellationToken ct = default);
    Task SetStateAsync(Guid moveId, MoveState state, CancellationToken ct = default);

    Task SetStatesAsync(IReadOnlyList<Guid> moveIds, MoveState state, CancellationToken ct = default);

    /// <summary>Moves still Planned or Copied: the app stopped in the middle of them.</summary>
    Task<IReadOnlyList<MoveRecord>> UnfinishedMovesAsync(CancellationToken ct = default);

    /// <summary>The newest batch of this kind that still has something done; null when there is none.</summary>
    Task<Guid?> LastBatchAsync(BatchKind kind, CancellationToken ct = default);

    /// <summary>Targets of the archive moves that are in effect.</summary>
    Task<IReadOnlyList<string>> ArchivedPathsAsync(CancellationToken ct = default);

    Task<IReadOnlyList<MoveRecord>> MovesOfBatchAsync(Guid batchId, CancellationToken ct = default);

    /// <summary>Adds or refreshes a photo. The mark and review batch of an existing row are kept while
    /// the file is the same one (length and modification time).</summary>
    Task UpsertPhotoAsync(PhotoRecord photo, CancellationToken ct = default);

    Task<IReadOnlyList<PhotoRecord>> PhotosAsync(CancellationToken ct = default);
    Task SetMarkAsync(string path, PhotoMark mark, CancellationToken ct = default);

    /// <summary>The same mark for many photos, saved together.</summary>
    Task SetMarksAsync(IReadOnlyList<string> paths, PhotoMark mark, CancellationToken ct = default);

    Task SetReviewedAsync(IReadOnlyList<string> paths, Guid batchId, CancellationToken ct = default);
    Task ClearReviewedAsync(Guid batchId, CancellationToken ct = default);

    /// <summary>The file moved: its cache and mark move with it. No row for the old path: nothing happens.</summary>
    Task RenamePhotoAsync(string oldPath, string newPath, CancellationToken ct = default);
}
