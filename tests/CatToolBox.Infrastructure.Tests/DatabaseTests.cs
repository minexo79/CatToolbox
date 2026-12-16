using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Infrastructure.Persistence;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

public sealed class DatabaseTests
{
    [Fact]
    public async Task TC_INF_DB_01_Migrate_creates_all_tables()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        await using var ctx = db.CreateDbContext();

        var tables = await ctx.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type='table'").ToListAsync();

        foreach (var expected in new[] { "Todos", "Categories", "MessageSources" })
            Assert.Contains(expected, tables);
    }

    [Fact]
    public async Task TC_INF_DB_02_Existing_database_with_pending_migrations_is_backed_up_first()
    {
        using var root = new TempRoot();
        root.Paths.EnsureCreated();
        // An existing database file that the migrations have not been applied to yet.
        await using (var conn = new SqliteConnection($"Data Source={root.Paths.DatabasePath}"))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE legacy (id INTEGER); INSERT INTO legacy VALUES (42);";
            await cmd.ExecuteNonQueryAsync();
        }
        SqliteConnection.ClearAllPools();

        var options = new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite($"Data Source={root.Paths.DatabasePath}").Options;
        var factory = new FileFactory(options);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 10, 8, 30, 0, TimeSpan.Zero));
        await new DatabaseInitializer(factory, root.Paths, clock, NullLogger<DatabaseInitializer>.Instance).InitializeAsync();

        var backup = Assert.Single(Directory.GetFiles(root.Paths.BackupDirectory, "cattoolbox-*.db"));
        Assert.Contains("20261110-083000", backup);
        // The backup is the pre-migration file: it has the legacy table but not the new schema.
        await using var check = new SqliteConnection($"Data Source={backup};Mode=ReadOnly");
        await check.OpenAsync();
        await using var q = check.CreateCommand();
        q.CommandText = "SELECT (SELECT COUNT(*) FROM sqlite_master WHERE name='legacy'), (SELECT COUNT(*) FROM sqlite_master WHERE name='Todos')";
        await using var reader = await q.ExecuteReaderAsync();
        await reader.ReadAsync();
        Assert.Equal(1, reader.GetInt32(0));
        Assert.Equal(0, reader.GetInt32(1));
    }

    [Fact]
    public async Task TC_INF_DB_02_Fresh_install_makes_no_backup()
    {
        using var root = new TempRoot();
        var options = new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite($"Data Source={root.Paths.DatabasePath}").Options;
        await new DatabaseInitializer(new FileFactory(options), root.Paths, TimeProvider.System, NullLogger<DatabaseInitializer>.Instance).InitializeAsync();

        Assert.Empty(Directory.GetFiles(root.Paths.BackupDirectory));
    }

    [Fact]
    public async Task TC_INF_DB_03_Seeding_is_done_once_and_is_repeatable()
    {
        using var root = new TempRoot();
        var options = new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite($"Data Source={root.Paths.DatabasePath}").Options;
        var init = new DatabaseInitializer(new FileFactory(options), root.Paths, TimeProvider.System, NullLogger<DatabaseInitializer>.Instance);

        await init.InitializeAsync();
        await init.InitializeAsync();

        await using var ctx = new CatToolBoxDbContext(options);
        Assert.Equal(DatabaseInitializer.DefaultCategoryNames("en").Count, await ctx.Categories.CountAsync());
    }

    [Theory]
    [InlineData("en", "Customer request")]
    [InlineData("zh-TW", "客戶需求")]
    public async Task TC_INF_DB_11_Seeded_names_follow_the_chosen_language(string language, string firstCategory)
    {
        using var root = new TempRoot();
        var options = new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite($"Data Source={root.Paths.DatabasePath}").Options;
        var init = new DatabaseInitializer(new FileFactory(options), root.Paths, TimeProvider.System, NullLogger<DatabaseInitializer>.Instance);

        await init.InitializeAsync(language);
        await init.InitializeAsync("en" == language ? "zh-TW" : "en"); // a later run in another language must not duplicate or rename

        await using var ctx = new CatToolBoxDbContext(options);
        var categories = await ctx.Categories.OrderBy(c => c.SortOrder).ToListAsync();
        Assert.Equal(5, categories.Count);
        Assert.Equal(firstCategory, categories[0].Name);
    }

    [Fact]
    public async Task TC_INF_DB_04_DateTimeOffset_round_trips_in_UTC_and_sorts_by_time()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var early = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.FromHours(8)); // 01:00 UTC
        var late = new DateTimeOffset(2026, 1, 1, 2, 0, 0, TimeSpan.Zero);          // later in absolute time
        var repo = new TodoRepository(db);
        await repo.AddAsync(new TodoItem { Title = "late", CreatedAt = late, UpdatedAt = late });
        await repo.AddAsync(new TodoItem { Title = "early", CreatedAt = early, UpdatedAt = early });

        var list = await repo.ListAsync(new Core.Abstractions.TodoFilter(View: TodoView.All));

        Assert.Equal(["late", "early"], list.Select(t => t.Title)); // newest first
        Assert.Equal(early.UtcDateTime, list.Single(t => t.Title == "early").CreatedAt.UtcDateTime);
    }

    [Fact]
    public async Task TC_INF_DB_05_Enums_are_stored_as_strings_except_priority()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        await new TodoRepository(db).AddAsync(new TodoItem
        {
            Title = "x", Status = TodoStatus.InProgress, Priority = Priority.Urgent,
        });

        await using var ctx = db.CreateDbContext();
        var status = await ctx.Database.SqlQueryRaw<string>("SELECT Status AS Value FROM Todos").SingleAsync();
        var priority = await ctx.Database.SqlQueryRaw<int>("SELECT Priority AS Value FROM Todos").SingleAsync();

        Assert.Equal("InProgress", status);
        Assert.Equal((int)Priority.Urgent, priority);
    }

    [Fact]
    public async Task TC_INF_DB_06_Soft_deleted_todos_are_hidden_except_in_trash()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var repo = new TodoRepository(db);
        var item = new TodoItem { Title = "gone", IsDeleted = true };
        await repo.AddAsync(item);
        await repo.AddAsync(new TodoItem { Title = "kept" });

        Assert.Equal(["kept"], (await repo.ListAsync(new(View: TodoView.All))).Select(t => t.Title));
        Assert.Equal(["gone"], (await repo.ListAsync(new(View: TodoView.Trash))).Select(t => t.Title));
        Assert.NotNull(await repo.GetAsync(item.Id)); // restore needs to find deleted rows
    }

    [Fact]
    public async Task TC_INF_DB_08_Deleting_a_category_keeps_its_todos_uncategorised()
    {
        await using var db = await TestDb.CreateMigratedAsync(seed: true);
        var categories = new CategoryRepository(db);
        var category = (await categories.ListAsync()).First();
        var todos = new TodoRepository(db);
        await todos.AddAsync(new TodoItem { Title = "t", CategoryId = category.Id });

        await categories.DeleteAsync(category.Id);

        var todo = Assert.Single(await todos.ListAsync(new(View: TodoView.All)));
        Assert.Null(todo.CategoryId);
        Assert.DoesNotContain(await categories.ListAsync(), c => c.Id == category.Id);
    }

    [Fact]
    public async Task TC_INF_DB_08_Category_names_are_unique_ignoring_case()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var repo = new CategoryRepository(db);
        await repo.AddAsync(new Category { Name = "Clients" });

        await Assert.ThrowsAsync<DbUpdateException>(() => repo.AddAsync(new Category { Name = "clients" }));
    }

    [Fact]
    public async Task TC_INF_DB_12_Database_from_0_1_1_is_backed_up_and_opens_with_its_data()
    {
        using var root = new TempRoot();
        var options = await CreateDatabaseWithHistoryAsync(root,
            "20261110022942_InitialCreate", "20261110035244_CustomerSources", "20261215034709_RemoveMail");
        var init = new DatabaseInitializer(new FileFactory(options), root.Paths, TimeProvider.System, NullLogger<DatabaseInitializer>.Instance);

        await init.InitializeAsync();

        await using var ctx = new CatToolBoxDbContext(options);
        // The old CustomerSources table / CustomerSourceId / CustomerName columns are renamed with their data.
        var todo = await ctx.Todos.Include(x => x.MessageSource).SingleAsync();
        Assert.Equal("from 0.1.1", todo.Title);
        Assert.Equal("Referral", todo.MessageSource?.Name);
        Assert.Equal("Mr. Wang", todo.Note);
        Assert.Empty(await ctx.Database.GetPendingMigrationsAsync());
        Assert.Single(Directory.GetFiles(root.Paths.BackupDirectory, "cattoolbox-*.db"));
    }

    [Fact]
    public async Task TC_INF_DB_12_Database_older_than_0_1_1_is_not_marked_as_migrated()
    {
        using var root = new TempRoot();
        string[] history = ["20261110022942_InitialCreate", "20261110035244_CustomerSources"];
        var options = await CreateDatabaseWithHistoryAsync(root, history);
        var init = new DatabaseInitializer(new FileFactory(options), root.Paths, TimeProvider.System, NullLogger<DatabaseInitializer>.Instance);

        await Assert.ThrowsAsync<SqliteException>(() => init.InitializeAsync());

        await using var ctx = new CatToolBoxDbContext(options);
        Assert.Equal(history, await ctx.Database.GetAppliedMigrationsAsync());
    }

    /// <summary>
    /// A database file with one todo (with a source and a customer name) and the given migration history. 0.1.1's three
    /// migrations produced exactly the schema of InitialCreate, so the file is that schema plus the old history rows.
    /// </summary>
    private static async Task<DbContextOptions<CatToolBoxDbContext>> CreateDatabaseWithHistoryAsync(TempRoot root, params string[] migrationIds)
    {
        root.Paths.EnsureCreated();
        var options = new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite($"Data Source={root.Paths.DatabasePath}").Options;
        await using var ctx = new CatToolBoxDbContext(options);
        await ctx.GetService<IMigrator>().MigrateAsync("20261215153853_InitialCreate");
        // Raw SQL: the current model no longer matches these column names.
        await ctx.Database.ExecuteSqlRawAsync("""
            INSERT INTO CustomerSources (Id, Name, SortOrder, IsDefault) VALUES ('11111111-1111-1111-1111-111111111111', 'Referral', 0, 0);
            INSERT INTO Todos (Id, Title, Priority, Status, CreatedAt, UpdatedAt, IsDeleted, CustomerSourceId, CustomerName)
            VALUES ('22222222-2222-2222-2222-222222222222', 'from 0.1.1', 1, 'Todo', 0, 0, 0, '11111111-1111-1111-1111-111111111111', 'Mr. Wang');
            """);
        await ctx.Database.ExecuteSqlRawAsync("DELETE FROM __EFMigrationsHistory");
        foreach (var id in migrationIds)
            await ctx.Database.ExecuteSqlAsync($"INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ({id}, '10.0.0')");
        return options;
    }

    private sealed class FileFactory(DbContextOptions<CatToolBoxDbContext> options) : IDbContextFactory<CatToolBoxDbContext>
    {
        public CatToolBoxDbContext CreateDbContext() => new(options);
    }
}
