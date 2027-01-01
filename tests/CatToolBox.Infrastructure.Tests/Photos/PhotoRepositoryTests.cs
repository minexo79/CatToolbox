using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests.Photos;

/// <summary>photos.db in a throw-away root, migrated.</summary>
public sealed class PhotoDb : IDisposable
{
    public TempRoot Root { get; } = new();
    public PhotoRepository Repository { get; }

    public PhotoDb()
    {
        Root.Paths.EnsureCreated();
        var services = new ServiceCollection();
        services.AddDbContextFactory<PhotoDbContext>(o => o.UseSqlite($"Data Source={Root.Paths.PhotoDatabasePath};Pooling=False"));
        var factory = services.BuildServiceProvider().GetRequiredService<IDbContextFactory<PhotoDbContext>>();
        new PhotoDatabaseInitializer(factory, Root.Paths).InitializeAsync().GetAwaiter().GetResult();
        Repository = new PhotoRepository(factory);
    }

    public void Dispose() => Root.Dispose();
}

public sealed class PhotoRepositoryTests : IDisposable
{
    private readonly PhotoDb _db = new();

    public void Dispose() => _db.Dispose();

    private static MoveRecord Move(Guid batch, BatchKind kind, DateTimeOffset at, MoveState state = MoveState.Planned) =>
        new() { BatchId = batch, UnitId = Guid.NewGuid(), Kind = kind, Source = @"C:\s\a.jpg", Target = @"D:\o\a.jpg", State = state, At = at };

    [Fact]
    public async Task Moves_round_trip_and_unfinished_ones_are_listed()
    {
        var move = Move(Guid.NewGuid(), BatchKind.Archive, DateTimeOffset.UnixEpoch);
        await _db.Repository.AddMovesAsync([move]);

        Assert.Equal(move.Id, Assert.Single(await _db.Repository.UnfinishedMovesAsync()).Id);
        await _db.Repository.SetStateAsync(move.Id, MoveState.Done);

        Assert.Empty(await _db.Repository.UnfinishedMovesAsync());
        Assert.Equal(MoveState.Done, Assert.Single(await _db.Repository.MovesOfBatchAsync(move.BatchId)).State);
    }

    [Fact]
    public async Task The_last_batch_is_the_newest_one_of_that_kind_with_something_done()
    {
        Guid older = Guid.NewGuid(), newer = Guid.NewGuid(), undone = Guid.NewGuid();
        var t = DateTimeOffset.UnixEpoch;
        await _db.Repository.AddMovesAsync(
        [
            Move(older, BatchKind.Archive, t, MoveState.Done),
            Move(newer, BatchKind.Archive, t.AddMinutes(1), MoveState.Done),
            Move(undone, BatchKind.Archive, t.AddMinutes(2), MoveState.Undone),
            Move(Guid.NewGuid(), BatchKind.Remove, t.AddMinutes(3), MoveState.Done),
        ]);

        Assert.Equal(newer, await _db.Repository.LastBatchAsync(BatchKind.Archive));
    }

    [Fact]
    public async Task A_mark_survives_a_rename_and_a_new_analysis()
    {
        var photo = new PhotoRecord { Path = @"C:\a.jpg", Length = 1, Sharpness = 5 };
        await _db.Repository.UpsertPhotoAsync(photo);
        await _db.Repository.SetMarksAsync([@"c:\A.JPG"], PhotoMark.Delete);
        await _db.Repository.UpsertPhotoAsync(photo with { Sharpness = 9 });
        await _db.Repository.RenamePhotoAsync(@"C:\a.jpg", @"C:\b.jpg");

        var stored = Assert.Single(await _db.Repository.PhotosAsync());

        Assert.Equal((@"C:\b.jpg", PhotoMark.Delete, 9d), (stored.Path, stored.Mark, stored.Sharpness));
    }

    [Fact]
    public void The_todo_database_is_not_touched()
    {
        Assert.False(File.Exists(_db.Root.Paths.DatabasePath));
    }
}
