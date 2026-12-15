using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;

namespace CatToolBox.Core.Tests;

public sealed class InMemoryTodoRepository : ITodoRepository
{
    public List<TodoItem> Items { get; } = [];

    public Task<IReadOnlyList<TodoItem>> ListAsync(TodoFilter filter, CancellationToken ct = default)
    {
        IEnumerable<TodoItem> q = Items;
        q = filter.View switch
        {
            TodoView.Trash => q.Where(t => t.IsDeleted),
            TodoView.Open => q.Where(t => !t.IsDeleted && t.Status is TodoStatus.Todo or TodoStatus.InProgress),
            TodoView.Done => q.Where(t => !t.IsDeleted && t.Status == TodoStatus.Done),
            _ => q.Where(t => !t.IsDeleted),
        };
        return Task.FromResult<IReadOnlyList<TodoItem>>(q.ToList());
    }

    public Task<TodoItem?> GetAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(Items.FirstOrDefault(t => t.Id == id));

    public Task AddAsync(TodoItem item, CancellationToken ct = default) { Items.Add(item); return Task.CompletedTask; }
    public Task UpdateAsync(TodoItem item, CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class InMemoryCategoryRepository : ICategoryRepository
{
    public List<Category> Items { get; } = [];
    public Task<IReadOnlyList<Category>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Category>>(Items.ToList());
    public Task AddAsync(Category category, CancellationToken ct = default) { Items.Add(category); return Task.CompletedTask; }
    public Task UpdateAsync(Category category, CancellationToken ct = default) => Task.CompletedTask;
    public Task DeleteAsync(Guid id, CancellationToken ct = default) { Items.RemoveAll(c => c.Id == id); return Task.CompletedTask; }
}

public sealed class InMemoryCustomerSourceRepository : ICustomerSourceRepository
{
    public List<CustomerSource> Items { get; } = [];
    public Task<IReadOnlyList<CustomerSource>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<CustomerSource>>(Items.ToList());
    public Task AddAsync(CustomerSource source, CancellationToken ct = default) { Items.Add(source); return Task.CompletedTask; }
    public Task UpdateAsync(CustomerSource source, CancellationToken ct = default) => Task.CompletedTask;
    public Task DeleteAsync(Guid id, CancellationToken ct = default) { Items.RemoveAll(s => s.Id == id); return Task.CompletedTask; }
}
