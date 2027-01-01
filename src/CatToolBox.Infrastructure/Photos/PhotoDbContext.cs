using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Persistence;

namespace CatToolBox.Infrastructure.Photos;

/// <summary>data\photos.db: the move journal and the analysis cache of the photo organizer.</summary>
public sealed class PhotoDbContext(DbContextOptions<PhotoDbContext> options) : DbContext(options)
{
    public DbSet<MoveRecord> Moves => Set<MoveRecord>();
    public DbSet<PhotoRecord> Photos => Set<PhotoRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        builder.Properties<MoveState>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<BatchKind>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<PhotoMark>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<MoveRecord>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.BatchId);
            e.HasIndex(x => x.State);
        });
        model.Entity<PhotoRecord>(e =>
        {
            e.HasKey(x => x.Path);
            e.Property(x => x.Path).UseCollation("NOCASE");   // Windows paths
        });
    }
}

/// <summary>Lets <c>dotnet ef migrations</c> create the context without starting the app.</summary>
internal sealed class PhotoDesignTimeFactory : IDesignTimeDbContextFactory<PhotoDbContext>
{
    public PhotoDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PhotoDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
