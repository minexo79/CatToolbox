using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;

namespace CatToolBox.Infrastructure.Tests.Photos;

/// <summary>Regressions found by the whole-branch review: folder safety, unit mix-ups and interrupted moves.</summary>
public sealed class ReviewFixTests : IDisposable
{
    private readonly PhotoDb _db = new();

    public void Dispose() => _db.Dispose();

    private MediaArchiver Archiver(bool sameVolume = true) =>
        new(_db.Repository, TimeProvider.System, NullLogger<MediaArchiver>.Instance, (_, _) => sameVolume);

    private string At(string relative) => Path.Combine(_db.Root.Paths.Root, relative);

    private string Write(string relative, string content)
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private async Task<Guid> Journal(params (PlannedMove Move, MoveState State)[] moves)
    {
        Guid batch = Guid.NewGuid(), unit = Guid.NewGuid();
        await _db.Repository.AddMovesAsync(moves.Select(m => new MoveRecord
        {
            BatchId = batch, UnitId = unit, Kind = BatchKind.Archive, Source = m.Move.Source, Target = m.Move.Target, State = m.State,
        }).ToList());
        return batch;
    }

    private static string UnusedDrive() =>
        Enumerable.Range('D', 'Z' - 'D').Select(c => $"{(char)c}:\\").First(d => !Directory.Exists(d));

    [Fact]
    public void A_drive_root_contains_what_is_on_it()
    {
        Assert.True(PhotoFolders.Contains(@"D:\", @"D:\photos"));
        Assert.True(PhotoFolders.Contains(@"D:\", @"D:\"));
        Assert.False(PhotoFolders.Contains(@"D:\", @"E:\photos"));
    }

    [Fact]
    public void A_whole_drive_cannot_be_the_staging_folder()
    {
        var settings = new PhotoSettings { StagingFolder = Path.GetPathRoot(_db.Root.Paths.Root)!, OutputFolder = UnusedDrive() };
        Directory.CreateDirectory(At("out"));

        Assert.NotNull(PhotoFolders.Check(settings with { OutputFolder = At("out") }));
    }

    [Fact]
    public void Folders_typed_with_forward_slashes_are_normalised()
    {
        var settings = new PhotoSettings { StagingFolder = "D:/in/", OutputFolder = "D:/photos" }.Normalize();

        Assert.Equal((@"D:\in", @"D:\photos"), (settings.StagingFolder, settings.OutputFolder));
    }

    [Fact]
    public void A_name_used_by_another_file_is_not_shared()
    {
        Write("o/IMG_1.JPG", "camera A");
        var raw = Write("s/IMG_1.CR2", "camera B");
        var unit = new PhotoUnit([new UnitFile(raw, MediaKind.Raw)]);

        var plan = ArchivePlanner.PlanInto(unit, At("o"), File.Exists, ((IMediaArchiver)Archiver()).SameContent);

        Assert.Equal("IMG_1_1.CR2", Path.GetFileName(Assert.Single(plan.Moves).Target));
    }

    [Fact]
    public async Task Resume_after_a_kill_during_a_rollback_never_leaves_half_a_unit()
    {
        var jpg = new PlannedMove(Write("s/a.jpg", "jpg"), At("o/a.jpg"));   // already back, the journal still says Done
        var raw = new PlannedMove(At("s/a.cr2"), Write("o/a.cr2", "raw"));
        var xmp = new PlannedMove(Write("s/a.xmp", "xmp"), At("o/a.xmp"));
        await Journal((jpg, MoveState.Done), (raw, MoveState.Done), (xmp, MoveState.Planned));

        await Archiver().ResumeAsync();

        Assert.All(new[] { jpg, raw, xmp }, m => Assert.True(File.Exists(m.Target) && !File.Exists(m.Source), m.Source));
    }

    [Fact]
    public async Task Resume_leaves_the_journal_alone_while_a_drive_is_absent()
    {
        var drive = UnusedDrive();
        var done = new PlannedMove(At("s/a.jpg"), drive + "o\\a.jpg");
        var waiting = new PlannedMove(Write("s/a.cr2", "raw"), drive + "o\\a.cr2");
        var batch = await Journal((done, MoveState.Done), (waiting, MoveState.Planned));

        Assert.Equal(1, await Archiver().ResumeAsync());

        Assert.Equal([MoveState.Done, MoveState.Planned],
            (await _db.Repository.MovesOfBatchAsync(batch)).Select(m => m.State).OrderByDescending(s => s == MoveState.Done));
        Assert.True(File.Exists(waiting.Source));
    }

    [Fact]
    public async Task A_locked_file_on_resume_takes_the_finished_ones_back_whatever_their_order()
    {
        var locked = new PlannedMove(Write("s/a.cr2", "raw"), At("o/a.cr2"));
        var done = new PlannedMove(At("s/a.jpg"), Write("o/a.jpg", "jpg"));
        await Journal((locked, MoveState.Planned), (done, MoveState.Done));
        using var hold = new FileStream(locked.Source, FileMode.Open, FileAccess.Read, FileShare.None);

        await Archiver().ResumeAsync();

        Assert.True(File.Exists(done.Source));
        Assert.False(File.Exists(done.Target));
    }

    [Fact]
    public async Task Another_disk_behind_the_same_drive_letter_is_copied_and_verified()
    {
        var move = new PlannedMove(Write("s/a.jpg", "jpg"), At("o/a.jpg"));
        var archiver = new MediaArchiver(_db.Repository, TimeProvider.System, NullLogger<MediaArchiver>.Instance,
            (_, _) => true, (_, _) => false);   // the system says: not the same volume

        var outcome = await archiver.MoveUnitAsync(Guid.NewGuid(), BatchKind.Archive, [move]);

        Assert.True(outcome.Success);
        Assert.Equal("jpg", File.ReadAllText(move.Target));
        Assert.False(File.Exists(move.Source));
    }

    [Fact]
    public async Task A_different_file_at_the_same_path_does_not_inherit_the_mark()
    {
        var path = At("o/IMG_1.jpg");
        await _db.Repository.UpsertPhotoAsync(new PhotoRecord { Path = path, Length = 10, ModifiedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
        await _db.Repository.SetMarksAsync([path], PhotoMark.Delete);
        await _db.Repository.SetReviewedAsync([path], Guid.NewGuid());

        await _db.Repository.UpsertPhotoAsync(new PhotoRecord { Path = path, Length = 11, ModifiedUtc = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc) });

        var photo = Assert.Single(await _db.Repository.PhotosAsync());
        Assert.Equal((PhotoMark.Keep, (Guid?)null), (photo.Mark, photo.ReviewBatch));
    }
}
