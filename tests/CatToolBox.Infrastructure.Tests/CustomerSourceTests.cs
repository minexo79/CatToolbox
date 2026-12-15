using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;
using CatToolBox.Infrastructure.Persistence;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

public sealed class CustomerSourceTests
{
    private sealed class Factory(DbContextOptions<CatToolBoxDbContext> options) : IDbContextFactory<CatToolBoxDbContext>
    {
        public CatToolBoxDbContext CreateDbContext() => new(options);
    }

    private static DatabaseInitializer InitializerFor(TempRoot root, out DbContextOptions<CatToolBoxDbContext> options)
    {
        options = new DbContextOptionsBuilder<CatToolBoxDbContext>().UseSqlite($"Data Source={root.Paths.DatabasePath}").Options;
        return new DatabaseInitializer(new Factory(options), root.Paths, TimeProvider.System, NullLogger<DatabaseInitializer>.Instance);
    }

    [Fact]
    public async Task TC_INF_SRC_01_Seeding_adds_the_default_sources_in_the_chosen_language_once()
    {
        using var root = new TempRoot();
        var init = InitializerFor(root, out var options);

        await init.InitializeAsync("zh-TW");
        await init.InitializeAsync("en"); // a later run must neither duplicate nor rename

        await using var ctx = new CatToolBoxDbContext(options);
        var sources = await ctx.CustomerSources.OrderBy(s => s.SortOrder).ToListAsync();
        Assert.Equal(["LINE", "電話", "Email", "其他"], sources.Select(s => s.Name));
        Assert.Equal(DefaultCustomerSources.EmailId, sources[2].Id);
    }

    [Fact]
    public async Task TC_INF_SRC_02_Add_rename_list_and_unique_name()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var repo = new CustomerSourceRepository(db);
        var a = new CustomerSource { Name = "Referral", SortOrder = 1 };
        await repo.AddAsync(a);
        await repo.AddAsync(new CustomerSource { Name = "Expo", SortOrder = 0 });

        a.Name = "Referral (friend)";
        await repo.UpdateAsync(a);

        Assert.Equal(["Expo", "Referral (friend)"], (await repo.ListAsync()).Select(s => s.Name));
        await Assert.ThrowsAsync<DbUpdateException>(() => repo.AddAsync(new CustomerSource { Name = "EXPO" })); // NOCASE unique index
    }

    [Fact]
    public async Task TC_INF_SRC_03_Deleting_a_source_keeps_its_todos_without_a_source()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var sources = new CustomerSourceRepository(db);
        var todos = new TodoRepository(db);
        var source = new CustomerSource { Name = "Referral" };
        await sources.AddAsync(source);
        await todos.AddAsync(new TodoItem { Title = "call", CustomerSourceId = source.Id });

        var before = Assert.Single(await todos.ListAsync(new(View: TodoView.All)));
        Assert.Equal("Referral", before.CustomerSource?.Name);

        await sources.DeleteAsync(source.Id);

        var after = Assert.Single(await todos.ListAsync(new(View: TodoView.All)));
        Assert.Null(after.CustomerSourceId);
        Assert.Null(after.CustomerSource);
    }

    [Fact]
    public async Task TC_INF_SRC_04_Update_can_change_and_clear_the_source_of_a_todo()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var s = new CustomerSource { Name = "Expo" };
        await new CustomerSourceRepository(db).AddAsync(s);
        var service = new TodoService(new TodoRepository(db), db.Clock);
        var item = await service.CreateAsync(new NewTodo("x"));

        await service.UpdateAsync(new TodoItem { Id = item.Id, Title = "x", CustomerSourceId = s.Id });
        Assert.Equal(s.Id, (await service.ListAsync(new(View: TodoView.All))).Single().CustomerSourceId);

        await service.UpdateAsync(new TodoItem { Id = item.Id, Title = "x", CustomerSourceId = null });
        Assert.Null((await service.ListAsync(new(View: TodoView.All))).Single().CustomerSourceId);
    }

    [Fact]
    public async Task TC_INF_SRC_06_Upgrade_converts_the_old_fixed_labels_into_sources()
    {
        using var root = new TempRoot();
        var init = InitializerFor(root, out var options);
        const string initial = "20261110022942_InitialCreate";
        root.Paths.EnsureCreated();

        // A database made by the previous build: fixed SourceLabel column, no CustomerSources table.
        await using (var old = new CatToolBoxDbContext(options))
        {
            await old.GetService<IMigrator>().MigrateAsync(initial);
            await old.Database.ExecuteSqlRawAsync(
                "INSERT INTO Todos (Id, Title, Priority, Status, IsDeleted, Origin, SourceLabel, CreatedAt, UpdatedAt) VALUES " +
                "('aaaaaaaa-0000-0000-0000-000000000001', 'via line', 1, 'Todo', 0, 'Manual', 'Line', 0, 0), " +
                "('aaaaaaaa-0000-0000-0000-000000000002', 'via phone', 1, 'Todo', 0, 'Manual', 'Phone', 0, 0), " +
                "('aaaaaaaa-0000-0000-0000-000000000003', 'no label', 1, 'Todo', 0, 'Manual', NULL, 0, 0)");
        }

        await init.InitializeAsync("zh-TW");

        await using var ctx = new CatToolBoxDbContext(options);
        var todos = await ctx.Todos.Include(t => t.CustomerSource).ToListAsync();
        Assert.Equal(3, todos.Count);
        Assert.Equal(DefaultCustomerSources.LineId, todos.Single(t => t.Title == "via line").CustomerSourceId);
        Assert.Equal("Phone", todos.Single(t => t.Title == "via phone").CustomerSource?.Name);
        Assert.Null(todos.Single(t => t.Title == "no label").CustomerSourceId);
        Assert.Equal(4, await ctx.CustomerSources.CountAsync()); // the four defaults, not duplicated by seeding
    }
}
