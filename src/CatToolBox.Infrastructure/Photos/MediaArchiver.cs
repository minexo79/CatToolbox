using System.Runtime.InteropServices;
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
    Func<string, string, bool>? sameVolume = null, Func<string, string, bool>? tryRename = null) : IMediaArchiver
{
    public const string PartialSuffix = ".partial";
    public const string MoveFailedKey = "Photo.Error.Move";
    public const string OccupiedKey = "Photo.Error.Occupied";

    private readonly Func<string, string, bool> _sameVolume = sameVolume ?? ((a, b) =>
        string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase));

    private readonly Func<string, string, bool> _tryRename = tryRename ?? TryRename;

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
        return await RunUnitAsync(records, resuming: false);
    }

    public async Task<int> ResumeAsync(CancellationToken ct = default)
    {
        var waiting = 0;
        foreach (var unit in (await repository.UnfinishedMovesAsync(ct)).GroupBy(m => m.UnitId))
        {
            ct.ThrowIfCancellationRequested();
            var all = (await repository.MovesOfBatchAsync(unit.First().BatchId, ct))
                .Where(m => m.UnitId == unit.Key && m.State != MoveState.Undone).ToList();
            // With a drive unplugged nothing can be judged: keep the journal as it is for a later start.
            if (all.Any(m => !DriveThere(m.Source) || !DriveThere(m.Target)))
            {
                waiting++;
                continue;
            }

            var outcome = await RunUnitAsync(all, resuming: true);
            logger.LogInformation("Resumed an interrupted photo move: success={Success}", outcome.Success);
        }

        return waiting;
    }

    private static bool DriveThere(string path) => Directory.Exists(Path.GetPathRoot(path));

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

    // On resume the disk says where each file is; the journal only says what was intended.
    private async Task<MoveOutcome> RunUnitAsync(IReadOnlyList<MoveRecord> records, bool resuming)
    {
        // Everything already at its target must go back too if a later file fails, whatever order the lines come in.
        var moved = resuming ? records.Where(r => File.Exists(r.Target) && !File.Exists(r.Source)).ToList() : [];
        foreach (var record in records)
        {
            try
            {
                // A finished file whose target is there needs nothing, whatever has since appeared at its old place.
                if (!(record.State == MoveState.Done && File.Exists(record.Target)))
                {
                    if (!resuming && File.Exists(record.Target))
                        throw new IOException($"Target exists: {record.Target}");
                    await MoveFileAsync(record.Source, record.Target, record.Id);
                }

                await repository.SetStateAsync(record.Id, MoveState.Done, CancellationToken.None);
                await repository.RenamePhotoAsync(record.Source, record.Target, CancellationToken.None);
                if (!moved.Contains(record))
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

    // journalId: the line to mark Copied; null while rolling back, which must not claim anything is done.
    private async Task MoveFileAsync(string source, string target, Guid? journalId)
    {
        var hasSource = File.Exists(source);
        if (File.Exists(target))
        {
            // The copy is there and may still need finishing.
            if (hasSource && !AreSame(source, target))
                throw new IOException($"Target exists: {target}");
            if (hasSource)
                Delete(source);
            return;
        }

        if (!hasSource)
            throw new FileNotFoundException("Source is gone", source);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // Equal roots can still be two disks (a junction, a mounted folder): only the system knows.
        if (_sameVolume(source, target) && _tryRename(source, target))
            return;

        Copy(source, target);
        if (journalId is { } id)
            await repository.SetStateAsync(id, MoveState.Copied, CancellationToken.None);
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

    // Each file that went back is marked Planned at once, so that a kill in the middle still shows an unfinished unit.
    private async Task RollBackAsync(IReadOnlyList<MoveRecord> records, IReadOnlyList<MoveRecord> moved)
    {
        var stuck = new List<Guid>();
        foreach (var record in moved.Reverse())
        {
            try
            {
                await MoveFileAsync(record.Target, record.Source, journalId: null);
                await repository.SetStateAsync(record.Id, MoveState.Planned, CancellationToken.None);
                await repository.RenamePhotoAsync(record.Target, record.Source, CancellationToken.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError(ex, "Could not put {Target} back", record.Target);
                stuck.Add(record.Id);   // stays Done, so it can still be undone by hand
            }
        }

        if (stuck.Count > 0)
            await repository.SetStatesAsync(stuck, MoveState.Done, CancellationToken.None);
        await repository.SetStatesAsync(records.Select(r => r.Id).Where(id => !stuck.Contains(id)).ToList(), MoveState.Undone,
            CancellationToken.None);
    }

    // MoveFileEx without "copy allowed": false when the two paths are not on one volume. Never overwrites.
    private static bool TryRename(string source, string target)
    {
        const int NotSameDevice = 17;
        if (MoveFileEx(Long(source), Long(target), 0))
            return true;
        var error = Marshal.GetLastPInvokeError();
        return error == NotSameDevice ? false : throw new IOException($"Could not rename {source} (Windows error {error})");

        static string Long(string path) => path.Length < 248 || path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path;
    }

    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string existing, string replacement, int flags);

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
            using (var written = new FileStream(partial, FileMode.Open, FileAccess.ReadWrite))
                written.Flush(flushToDisk: true);   // on the disk, not in a cache, before the source is deleted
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
