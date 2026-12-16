using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;
using CatToolBox.Infrastructure.Persistence;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

public sealed class MessageSourceTests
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
        var sources = await ctx.MessageSources.OrderBy(s => s.SortOrder).ToListAsync();
        Assert.Equal(["LINE", "電話", "Email", "其他"], sources.Select(s => s.Name));
        Assert.Equal(DefaultMessageSources.EmailId, sources[2].Id);
    }

    [Fact]
    public async Task TC_INF_SRC_02_Add_rename_list_and_unique_name()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var repo = new MessageSourceRepository(db);
        var a = new MessageSource { Name = "Referral", SortOrder = 1 };
        await repo.AddAsync(a);
        await repo.AddAsync(new MessageSource { Name = "Expo", SortOrder = 0 });

        a.Name = "Referral (friend)";
        await repo.UpdateAsync(a);

        Assert.Equal(["Expo", "Referral (friend)"], (await repo.ListAsync()).Select(s => s.Name));
        await Assert.ThrowsAsync<DbUpdateException>(() => repo.AddAsync(new MessageSource { Name = "EXPO" })); // NOCASE unique index
    }

    [Fact]
    public async Task TC_INF_SRC_03_Deleting_a_source_keeps_its_todos_without_a_source()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var sources = new MessageSourceRepository(db);
        var todos = new TodoRepository(db);
        var source = new MessageSource { Name = "Referral" };
        await sources.AddAsync(source);
        await todos.AddAsync(new TodoItem { Title = "call", MessageSourceId = source.Id });

        var before = Assert.Single(await todos.ListAsync(new(View: TodoView.All)));
        Assert.Equal("Referral", before.MessageSource?.Name);

        await sources.DeleteAsync(source.Id);

        var after = Assert.Single(await todos.ListAsync(new(View: TodoView.All)));
        Assert.Null(after.MessageSourceId);
        Assert.Null(after.MessageSource);
    }

    [Fact]
    public async Task TC_INF_SRC_04_Update_can_change_and_clear_the_source_of_a_todo()
    {
        await using var db = await TestDb.CreateMigratedAsync();
        var s = new MessageSource { Name = "Expo" };
        await new MessageSourceRepository(db).AddAsync(s);
        var service = new TodoService(new TodoRepository(db), db.Clock);
        var item = await service.CreateAsync(new NewTodo("x"));

        await service.UpdateAsync(new TodoItem { Id = item.Id, Title = "x", MessageSourceId = s.Id });
        Assert.Equal(s.Id, (await service.ListAsync(new(View: TodoView.All))).Single().MessageSourceId);

        await service.UpdateAsync(new TodoItem { Id = item.Id, Title = "x", MessageSourceId = null });
        Assert.Null((await service.ListAsync(new(View: TodoView.All))).Single().MessageSourceId);
    }
}
