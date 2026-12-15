using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;

namespace CatToolBox.Infrastructure.Persistence;

/// <summary>
/// EF Core model for CatToolBox (SQLite).
///
/// Storage decisions (see docs/domain-knowledge):
///  * DateTimeOffset → UTC ticks (long): SQLite cannot sort/compare DateTimeOffset text reliably.
///  * Enums → strings (readable, safe against re-ordering), EXCEPT Priority, which is stored as an
///    integer so that "ORDER BY priority" sorts Urgent > High > Normal > Low.
///  * Todos are soft-deleted through a global query filter; the Trash view bypasses it explicitly.
/// </summary>
public sealed class CatToolBoxDbContext(DbContextOptions<CatToolBoxDbContext> options) : DbContext(options)
{
    public DbSet<TodoItem> Todos => Set<TodoItem>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<CustomerSource> CustomerSources => Set<CustomerSource>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        builder.Properties<TodoStatus>().HaveConversion<string>().HaveMaxLength(20);
        // Priority intentionally keeps the default integer mapping (needed for ordering).
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<TodoItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).IsRequired().HasMaxLength(200);
            e.Property(x => x.CustomerName).HasMaxLength(200);
            e.HasQueryFilter(x => !x.IsDeleted);
            e.HasIndex(x => new { x.IsDeleted, x.Status });
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.CustomerSource).WithMany().HasForeignKey(x => x.CustomerSourceId).OnDelete(DeleteBehavior.SetNull);
        });

        model.Entity<CustomerSource>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(100).UseCollation("NOCASE");
            e.HasIndex(x => x.Name).IsUnique();
        });

        model.Entity<Category>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(100).UseCollation("NOCASE");
            e.Property(x => x.ColorHex).IsRequired().HasMaxLength(7);
            e.HasIndex(x => x.Name).IsUnique();
        });
    }
}

public sealed class UtcTicksConverter : ValueConverter<DateTimeOffset, long>
{
    public UtcTicksConverter() : base(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero)) { }
}

/// <summary>Lets <c>dotnet ef migrations</c> create the context without starting the WPF app.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<CatToolBoxDbContext>
{
    public CatToolBoxDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
