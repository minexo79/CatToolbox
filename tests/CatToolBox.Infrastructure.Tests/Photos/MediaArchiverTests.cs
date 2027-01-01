using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class MediaArchiverTests : IDisposable
{
    private static readonly DateTime Created = new(2020, 1, 2, 3, 4, 5);
    private static readonly DateTime Modified = new(2019, 6, 7, 8, 9, 10);
    private readonly PhotoDb _db = new();

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_db.Root.Paths.Root, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        _db.Dispose();
    }

    private MediaArchiver Archiver(bool sameVolume = true) =>
        new(_db.Repository, TimeProvider.System, NullLogger<MediaArchiver>.Instance, (_, _) => sameVolume);

    private string At(string relative) => Path.Combine(_db.Root.Paths.Root, relative);

    private string Write(string relative, string content)
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        File.SetCreationTime(path, Created);
        File.SetLastWriteTime(path, Modified);
        return path;
    }

    private PlannedMove[] Unit() =>
    [
        new(Write("s/a.jpg", "jpg"), At("o/a.jpg")),
        new(Write("s/a.cr2", "raw"), At("o/a.cr2")),
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_unit_moves_and_keeps_its_times_and_attributes(bool sameVolume)
    {
        var moves = Unit();
        File.SetAttributes(moves[0].Source, FileAttributes.ReadOnly);   // the camera's "protect" flag

        var outcome = await Archiver(sameVolume).MoveUnitAsync(Guid.NewGuid(), BatchKind.Archive, moves);

        Assert.True(outcome.Success);
        Assert.All(moves, m => Assert.False(File.Exists(m.Source)));
        Assert.Equal("jpg", File.ReadAllText(moves[0].Target));
        Assert.Equal((Created, Modified), (File.GetCreationTime(moves[0].Target), File.GetLastWriteTime(moves[0].Target)));
        Assert.True(File.GetAttributes(moves[0].Target).HasFlag(FileAttributes.ReadOnly));
        Assert.Empty(await _db.Repository.UnfinishedMovesAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_locked_file_leaves_the_whole_unit_where_it_was(bool sameVolume)
    {
        var moves = Unit();
        using var locked = new FileStream(moves[1].Source, FileMode.Open, FileAccess.Read, FileShare.None);

        var outcome = await Archiver(sameVolume).MoveUnitAsync(Guid.NewGuid(), BatchKind.Archive, moves);

        Assert.False(outcome.Success);
        Assert.Equal(moves[1].Source, outcome.FailedPath);
        Assert.All(moves, m => Assert.True(File.Exists(m.Source)));
        Assert.All(moves, m => Assert.False(File.Exists(m.Target)));
        Assert.Empty(await _db.Repository.UnfinishedMovesAsync());
    }

    [Fact]
    public async Task A_copy_whose_source_cannot_be_removed_is_taken_back()
    {
        var moves = Unit();
        using var reader = new FileStream(moves[0].Source, FileMode.Open, FileAccess.Read, FileShare.Read);   // copyable, not deletable

        var outcome = await Archiver(sameVolume: false).MoveUnitAsync(Guid.NewGuid(), BatchKind.Archive, moves);

        Assert.False(outcome.Success);
        Assert.False(File.Exists(moves[0].Target));
        Assert.True(File.Exists(moves[0].Source));
    }

    [Fact]
    public async Task An_existing_target_is_never_overwritten()
    {
        var moves = Unit();
        Write("o/a.cr2", "someone else's");

        var outcome = await Archiver().MoveUnitAsync(Guid.NewGuid(), BatchKind.Archive, moves);

        Assert.False(outcome.Success);
        Assert.Equal("someone else's", File.ReadAllText(moves[1].Target));
        Assert.All(moves, m => Assert.True(File.Exists(m.Source)));
    }

    private async Task<Guid> Journal(PlannedMove[] moves, MoveState state)
    {
        Guid batch = Guid.NewGuid(), unit = Guid.NewGuid();
        await _db.Repository.AddMovesAsync(moves.Select(m => new MoveRecord
        {
            BatchId = batch, UnitId = unit, Kind = BatchKind.Archive, Source = m.Source, Target = m.Target, State = state,
        }).ToList());
        return batch;
    }

    [Fact]
    public async Task An_interrupted_unit_is_finished_on_resume()
    {
        var moves = Unit();
        Write("o/a.jpg", "jpg");                    // copied, source not yet removed
        Write("o/a.cr2.partial", "half a copy");    // the second one was mid-copy
        var batch = await Journal(moves, MoveState.Planned);

        await Archiver(sameVolume: false).ResumeAsync();

        Assert.All(moves, m => Assert.False(File.Exists(m.Source)));
        Assert.Equal("raw", File.ReadAllText(moves[1].Target));
        Assert.False(File.Exists(moves[1].Target + ".partial"));
        Assert.All(await _db.Repository.MovesOfBatchAsync(batch), m => Assert.Equal(MoveState.Done, m.State));
    }

    [Fact]
    public async Task Resume_keeps_both_files_when_the_target_holds_something_else()
    {
        var moves = Unit()[..1];
        Write("o/a.jpg", "different");
        await Journal(moves, MoveState.Planned);

        await Archiver().ResumeAsync();

        Assert.Equal("jpg", File.ReadAllText(moves[0].Source));
        Assert.Equal("different", File.ReadAllText(moves[0].Target));
        Assert.Empty(await _db.Repository.UnfinishedMovesAsync());
    }

    [Fact]
    public async Task Undo_puts_a_batch_back_and_the_mark_follows()
    {
        var moves = Unit();
        var archiver = Archiver();
        var batch = Guid.NewGuid();
        await _db.Repository.UpsertPhotoAsync(new PhotoRecord { Path = moves[0].Source });
        await archiver.MoveUnitAsync(batch, BatchKind.Archive, moves);
        Assert.Equal(moves[0].Target, Assert.Single(await _db.Repository.PhotosAsync()).Path);

        var outcomes = await archiver.UndoBatchAsync(batch);

        Assert.True(Assert.Single(outcomes).Success);
        Assert.All(moves, m => Assert.True(File.Exists(m.Source)));
        Assert.Equal(moves[0].Source, Assert.Single(await _db.Repository.PhotosAsync()).Path);
        Assert.Null(await _db.Repository.LastBatchAsync(BatchKind.Archive));
    }

    [Fact]
    public async Task Undo_does_not_overwrite_a_file_that_took_the_old_place()
    {
        var moves = Unit();
        var archiver = Archiver();
        var batch = Guid.NewGuid();
        await archiver.MoveUnitAsync(batch, BatchKind.Archive, moves);
        Write("s/a.cr2", "a new file");

        var outcomes = await archiver.UndoBatchAsync(batch);

        Assert.False(Assert.Single(outcomes).Success);
        Assert.Equal("a new file", File.ReadAllText(moves[1].Source));
        Assert.All(moves, m => Assert.True(File.Exists(m.Target)));
    }
}
