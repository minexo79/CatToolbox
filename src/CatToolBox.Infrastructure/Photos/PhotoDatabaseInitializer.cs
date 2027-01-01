using Microsoft.EntityFrameworkCore;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.Infrastructure.Photos;

/// <summary>Creates or upgrades photos.db at start-up.</summary>
public sealed class PhotoDatabaseInitializer(IDbContextFactory<PhotoDbContext> factory, IAppPaths paths)
{
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        paths.EnsureCreated();
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Database.MigrateAsync(ct);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
    }
}
