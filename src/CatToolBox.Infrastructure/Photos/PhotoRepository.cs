using Microsoft.EntityFrameworkCore;
using CatToolBox.Core.Photos;

namespace CatToolBox.Infrastructure.Photos;

/// <summary>A short-lived context per call, like the other repositories.</summary>
public sealed class PhotoRepository(IDbContextFactory<PhotoDbContext> factory) : IPhotoRepository
{
    public async Task AddMovesAsync(IReadOnlyList<MoveRecord> moves, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Moves.AddRange(moves);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetStateAsync(Guid moveId, MoveState state, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Moves.Where(m => m.Id == moveId).ExecuteUpdateAsync(s => s.SetProperty(m => m.State, state), ct);
    }

    public async Task<IReadOnlyList<MoveRecord>> UnfinishedMovesAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Moves.AsNoTracking().Where(m => m.State == MoveState.Planned || m.State == MoveState.Copied).ToListAsync(ct);
    }

    public async Task<Guid?> LastBatchAsync(BatchKind kind, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Moves.Where(m => m.Kind == kind && m.State == MoveState.Done)
            .OrderByDescending(m => m.At).Select(m => (Guid?)m.BatchId).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<MoveRecord>> MovesOfBatchAsync(Guid batchId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Moves.AsNoTracking().Where(m => m.BatchId == batchId).ToListAsync(ct);
    }

    public async Task UpsertPhotoAsync(PhotoRecord photo, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var mark = await db.Photos.Where(p => p.Path == photo.Path).Select(p => (PhotoMark?)p.Mark).FirstOrDefaultAsync(ct);
        if (mark is { } kept)
            db.Photos.Update(photo with { Mark = kept });
        else
            db.Photos.Add(photo);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PhotoRecord>> PhotosAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Photos.AsNoTracking().ToListAsync(ct);
    }

    public async Task SetMarkAsync(string path, PhotoMark mark, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Photos.Where(p => p.Path == path).ExecuteUpdateAsync(s => s.SetProperty(p => p.Mark, mark), ct);
    }

    public async Task RenamePhotoAsync(string oldPath, string newPath, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var photo = await db.Photos.AsNoTracking().FirstOrDefaultAsync(p => p.Path == oldPath, ct);
        if (photo is null)
            return;

        // The path is the key, so the row is replaced; a stale row under the new path goes too.
        await db.Photos.Where(p => p.Path == oldPath || p.Path == newPath).ExecuteDeleteAsync(ct);
        db.Photos.Add(photo with { Path = newPath });
        await db.SaveChangesAsync(ct);
    }
}
