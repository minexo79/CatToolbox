using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Persistence;

namespace CatToolBox.TestSupport;

/// <summary>Hands out contexts over one open SQLite in-memory connection (the DB lives as long as the connection).</summary>
public sealed class TestDb : IDbContextFactory<CatToolBoxDbContext>, IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CatToolBoxDbContext> _options;

    public TestDb()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite(_connection).Options;
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.Zero));

    public CatToolBoxDbContext CreateDbContext() => new(_options);

    /// <summary>Applies the real migrations; optionally seeds the default categories.</summary>
    public static async Task<TestDb> CreateMigratedAsync(bool seed = false)
    {
        var db = new TestDb();
        await using (var ctx = db.CreateDbContext())
            await ctx.Database.MigrateAsync();

        if (seed)
        {
            var paths = new AppPaths(Path.Combine(Path.GetTempPath(), "cattoolbox-unused")); // seeding never touches files
            await new DatabaseInitializer(db, paths, db.Clock, NullLogger<DatabaseInitializer>.Instance).SeedDefaultsAsync();
        }
        return db;
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
}

/// <summary>A temp folder acting as the CatToolBox root; removed together with the test.</summary>
public sealed class TempRoot : IDisposable
{
    public TempRoot() => Paths = new AppPaths(Path.Combine(Path.GetTempPath(), "cattoolbox-tests-" + Guid.NewGuid().ToString("N")));

    public AppPaths Paths { get; }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Paths.Root))
            Directory.Delete(Paths.Root, recursive: true);
    }
}
