using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

public sealed class MailRemovalMigrationTests
{
    private const string Category = "AAAAAAAA-0000-4000-8000-000000000001";
    private const string Source = "BBBBBBBB-0000-4000-8000-000000000001";

    [Fact]
    public async Task Upgrading_keeps_todos_and_drops_mail_tables()
    {
        await using var db = new TestDb();
        await using (var old = db.CreateDbContext())
        {
            await old.GetService<IMigrator>().MigrateAsync("20261110035244_CustomerSources");
            await old.Database.ExecuteSqlRawAsync($"INSERT INTO Categories (Id, Name, ColorHex, SortOrder, IsDefault) VALUES ('{Category}', 'VIP', '#000000', 0, 0)");
            await old.Database.ExecuteSqlRawAsync($"INSERT INTO CustomerSources (Id, Name, SortOrder, IsDefault) VALUES ('{Source}', 'Walk-in', 0, 0)");
            await old.Database.ExecuteSqlRawAsync(
                "INSERT INTO Todos (Id, Title, Priority, Status, IsDeleted, Origin, CategoryId, CustomerSourceId, CreatedAt, UpdatedAt) VALUES " +
                $"('CCCCCCCC-0000-4000-8000-000000000001', 'kept', 2, 'Todo', 0, 'Email', '{Category}', '{Source}', 0, 0)");
            await old.Database.ExecuteSqlRawAsync(
                "INSERT INTO Todos (Id, Title, Priority, Status, IsDeleted, Origin, CreatedAt, UpdatedAt) VALUES " +
                "('CCCCCCCC-0000-4000-8000-000000000002', 'trashed', 1, 'Todo', 1, 'Manual', 0, 0)");
        }

        await using var upgraded = db.CreateDbContext();
        await upgraded.Database.MigrateAsync();

        Assert.Equal(2, await upgraded.Todos.IgnoreQueryFilters().CountAsync());
        var kept = await upgraded.Todos.Include(t => t.Category).Include(t => t.CustomerSource).SingleAsync();
        Assert.Equal(("kept", "VIP", "Walk-in"), (kept.Title, kept.Category!.Name, kept.CustomerSource!.Name));

        var tables = await upgraded.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type='table'").ToListAsync();
        Assert.DoesNotContain("InboxMessages", tables);
        Assert.DoesNotContain("SourceAccounts", tables);
        Assert.DoesNotContain("SyncStates", tables);
    }
}
