using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using CatToolBox.Core.Photos;

namespace CatToolBox.Infrastructure.Photos;

/// <summary>
/// Moves units with a journal.
///
/// Flow of one unit:
///   1. Write one Planned line per file.
///   2. Same volume: rename. Across volumes: copy to "name.partial" → compare SHA-256 → rename → set the times → Copied
///      → delete the source.
///   3. Any file fails: the ones already moved go back, every line of the unit becomes Undone.
/// A target that exists is never overwritten. The only files ever deleted are a source whose copy was verified, the
/// app's own ".partial", and a copy it just made while the identical source is still there.
/// 先寫紀錄再搬；跨磁碟先複製驗證再刪來源；整個單位要嘛全搬、要嘛全不搬。
/// </summary>
public sealed class MediaArchiver(IPhotoRepository repository, TimeProvider clock, ILogger<MediaArchiver> logger,
    Func<string, string, bool>? sameVolume = null) : IMediaArchiver
{
    public const string PartialSuffix = ".partial";
    public const string MoveFailedKey = "Photo.Error.Move";
    public const string OccupiedKey = "Photo.Error.Occupied";

    private readonly Func<string, string, bool> _sameVolume = sameVolume ?? ((a, b) =>
        string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase));

    public async Task<MoveOutcome> MoveUnitAsync(Guid batchId, BatchKind kind, IReadOnlyList<PlannedMove> moves, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();   // between units only: a started unit is finished
        var unit = Guid.NewGuid();
        var records = moves.Select(m => new MoveRecord
        {
            BatchId = batchId, UnitId = unit, Kind = kind, Source = m.Source, Target = m.Target,
            State = MoveState.Planned, At = clock.GetUtcNow(),
        }).ToList();
        await repository.AddMovesAsync(records, CancellationToken.None);
        return await RunUnitAsync(records);
    }

    public async Task ResumeAsync(CancellationToken ct = default)
    {
        foreach (var unit in (await repository.UnfinishedMovesAsync(ct)).GroupBy(m => m.UnitId))
        {
            ct.ThrowIfCancellationRequested();
            var all = (await repository.MovesOfBatchAsync(unit.First().BatchId, ct)).Where(m => m.UnitId == unit.Key).ToList();
            var outcome = await RunUnitAsync(all.Where(m => m.State != MoveState.Undone).ToList());
            logger.LogInformation("Resumed an interrupted photo move: success={Success}", outcome.Success);
        }
    }

    public async Task<IReadOnlyList<MoveOutcome>> UndoBatchAsync(Guid batchId, CancellationToken ct = default)
    {
        var done = (await repository.MovesOfBatchAsync(batchId, ct)).Where(m => m.State == MoveState.Done).ToList();
        var undoBatch = Guid.NewGuid();
        var outcomes = new List<MoveOutcome>();
        foreach (var unit in done.GroupBy(m => m.UnitId))
        {
            ct.ThrowIfCancellationRequested();
            // A file that is already back (an earlier undo that was interrupted) needs no move.
            var pending = unit.Where(m => !(File.Exists(m.Source) && !File.Exists(m.Target))).ToList();
            var blocked = pending.FirstOrDefault(m => File.Exists(m.Source) || !File.Exists(m.Target));
            var outcome = blocked is not null
                ? new MoveOutcome(false, File.Exists(blocked.Source) ? OccupiedKey : MoveFailedKey, blocked.Source)
                : pending.Count == 0
                    ? new MoveOutcome(true)
                    : await MoveUnitAsync(undoBatch, BatchKind.Undo, pending.Select(m => new PlannedMove(m.Target, m.Source)).ToList(), ct);
            if (outcome.Success)
            {
                foreach (var m in unit)
                    await repository.SetStateAsync(m.Id, MoveState.Undone, CancellationToken.None);
            }

            outcomes.Add(outcome);
        }

        return outcomes;
    }

    private async Task<MoveOutcome> RunUnitAsync(IReadOnlyList<MoveRecord> records)
    {
        var moved = new List<MoveRecord>();
        foreach (var record in records)
        {
            try
            {
                if (record.State != MoveState.Done)
                    await MoveOneAsync(record);
                moved.Add(record);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not move {Source}", record.Source);
                await RollBackAsync(records, moved);
                return new MoveOutcome(false, MoveFailedKey, record.Source);
            }
        }

        return new MoveOutcome(true);
    }

    private async Task MoveOneAsync(MoveRecord record)
    {
        var (source, target) = (record.Source, record.Target);
        var hasSource = File.Exists(source);
        if (File.Exists(target))
        {
            // Only a resumed move gets here with a target of its own: the copy is there and may still need finishing.
            if (hasSource && !AreSame(source, target))
                throw new IOException($"Target exists: {target}");
            if (hasSource)
                Delete(source);
        }
        else
        {
            if (!hasSource)
                throw new FileNotFoundException("Source is gone", source);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (_sameVolume(source, target))
            {
                File.Move(source, target);
            }
            else
            {
                Copy(source, target);
                await repository.SetStateAsync(record.Id, MoveState.Copied, CancellationToken.None);
                try
                {
                    Delete(source);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Delete(target);   // the source is still there with the same content
                    throw;
                }
            }
        }

        await repository.SetStateAsync(record.Id, MoveState.Done, CancellationToken.None);
        await repository.RenamePhotoAsync(source, target, CancellationToken.None);
    }

    private async Task RollBackAsync(IReadOnlyList<MoveRecord> records, IReadOnlyList<MoveRecord> moved)
    {
        var stuck = new List<Guid>();
        foreach (var record in moved.Reverse())
        {
            try
            {
                await MoveOneAsync(record with { Source = record.Target, Target = record.Source, State = MoveState.Planned });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError(ex, "Could not put {Target} back", record.Target);
                stuck.Add(record.Id);   // stays Done, so it can still be undone by hand
            }
        }

        foreach (var record in records)
        {
            await repository.SetStateAsync(record.Id, stuck.Contains(record.Id) ? MoveState.Done : MoveState.Undone, CancellationToken.None);
        }
    }

    /// <summary>Copies through a ".partial" name and checks the content before the file gets its real name.</summary>
    internal static void Copy(string source, string target)
    {
        var partial = target + PartialSuffix;
        var attributes = File.GetAttributes(source);
        Remove(partial);
        try
        {
            File.Copy(source, partial);
            File.SetAttributes(partial, FileAttributes.Normal);
            if (!AreSame(source, partial))
                throw new IOException($"Copy differs from the source: {source}");
            File.SetCreationTimeUtc(partial, File.GetCreationTimeUtc(source));
            File.SetLastWriteTimeUtc(partial, File.GetLastWriteTimeUtc(source));
            File.Move(partial, target);
            File.SetAttributes(target, attributes);
        }
        finally
        {
            Remove(partial);
        }
    }

    bool IMediaArchiver.SameContent(string first, string second) => AreSame(first, second);

    internal static bool AreSame(string first, string second)
    {
        if (new FileInfo(first).Length != new FileInfo(second).Length)
            return false;
        return Hash(first).AsSpan().SequenceEqual(Hash(second));

        static byte[] Hash(string path)
        {
            using var stream = File.OpenRead(path);
            return SHA256.HashData(stream);
        }
    }

    // A camera's "protect" flag makes a file read-only, which would block the delete.
    private static void Delete(string path)
    {
        var attributes = File.GetAttributes(path);
        File.SetAttributes(path, FileAttributes.Normal);
        try
        {
            File.Delete(path);
        }
        catch
        {
            File.SetAttributes(path, attributes);
            throw;
        }
    }

    private static void Remove(string path)
    {
        if (!File.Exists(path))
            return;
        File.SetAttributes(path, FileAttributes.Normal);
        File.Delete(path);
    }
}
