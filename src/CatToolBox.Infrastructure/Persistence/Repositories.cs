using Microsoft.EntityFrameworkCore;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;

namespace CatToolBox.Infrastructure.Persistence;

// Every repository opens a short-lived DbContext per call (IDbContextFactory). A long-lived context in
// a WPF app would keep stale tracked entities alive across screens. 每次呼叫使用短生命週期 DbContext。

public sealed class TodoRepository(IDbContextFactory<CatToolBoxDbContext> factory) : ITodoRepository
{
    public async Task<IReadOnlyList<TodoItem>> ListAsync(TodoFilter filter, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        IQueryable<TodoItem> q = db.Todos.AsNoTracking().Include(t => t.Category).Include(t => t.CustomerSource);

        // View: the Trash is the only place that may see soft-deleted rows.
        q = filter.View switch
        {
            TodoView.Trash => q.IgnoreQueryFilters().Where(t => t.IsDeleted),
            TodoView.Open => q.Where(t => t.Status == TodoStatus.Todo || t.Status == TodoStatus.InProgress),
            TodoView.Done => q.Where(t => t.Status == TodoStatus.Done),
            _ => q,
        };

        if (filter.Priority is { } priority)
            q = q.Where(t => t.Priority == priority);

        if (filter.UncategorizedOnly)
            q = q.Where(t => t.CategoryId == null);
        else if (filter.CategoryId is { } categoryId)
            q = q.Where(t => t.CategoryId == categoryId);

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var pattern = "%" + EscapeLike(filter.SearchText.Trim()) + "%";
            q = q.Where(t => EF.Functions.Like(t.Title, pattern, "\\")
                          || (t.Description != null && EF.Functions.Like(t.Description, pattern, "\\"))
                          || (t.CustomerName != null && EF.Functions.Like(t.CustomerName, pattern, "\\")));
        }

        // Order: open first → priority high→low → due date soon→late (none last) → newest first.
        return await q
            .OrderBy(t => t.Status == TodoStatus.Done || t.Status == TodoStatus.Archived)
            .ThenByDescending(t => t.Priority)
            .ThenBy(t => t.DueDate == null)
            .ThenBy(t => t.DueDate)
            .ThenByDescending(t => t.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<TodoItem?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Todos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
    }

    public async Task AddAsync(TodoItem item, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        item.Category = null;
        item.CustomerSource = null;
        db.Todos.Add(item);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(TodoItem item, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var tracked = await db.Todos.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == item.Id, ct)
            ?? throw new InvalidOperationException($"Todo {item.Id} no longer exists.");
        // Copy scalar values only; navigation properties on the incoming object are ignored.
        db.Entry(tracked).CurrentValues.SetValues(item);
        await db.SaveChangesAsync(ct);
    }

    private static string EscapeLike(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}

public sealed class CategoryRepository(IDbContextFactory<CatToolBoxDbContext> factory) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);
    }

    public async Task AddAsync(Category category, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Category category, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Categories.Update(category);
        await db.SaveChangesAsync(ct);
    }

    // The FK is ON DELETE SET NULL, so todos using the category simply become uncategorised.
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Categories.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
    }
}

public sealed class CustomerSourceRepository(IDbContextFactory<CatToolBoxDbContext> factory) : ICustomerSourceRepository
{
    public async Task<IReadOnlyList<CustomerSource>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.CustomerSources.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(ct);
    }

    public async Task AddAsync(CustomerSource source, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.CustomerSources.Add(source);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(CustomerSource source, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.CustomerSources.Update(source);
        await db.SaveChangesAsync(ct);
    }

    // The FK is ON DELETE SET NULL, so todos using the source simply lose it.
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.CustomerSources.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
    }
}
