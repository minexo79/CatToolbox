using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;

namespace CatToolBox.Core.Services;

public sealed record NewTodo(
    string Title,
    string? Description = null,
    Priority Priority = Priority.Normal,
    Guid? CategoryId = null,
    DateTimeOffset? DueDate = null,
    Guid? CustomerSourceId = null,
    string? CustomerName = null);

/// <summary>
/// Business rules for todos: validation, timestamps, completion and soft delete.
/// 待辦的商業規則：驗證、時間戳、完成狀態與軟刪除。
/// </summary>
public sealed class TodoService(ITodoRepository repository, TimeProvider clock)
{
    public const int MaxTitleLength = 200;

    public Task<IReadOnlyList<TodoItem>> ListAsync(TodoFilter filter, CancellationToken ct = default) =>
        repository.ListAsync(filter, ct);

    /// <summary>Creates a manually entered todo.</summary>
    public async Task<TodoItem> CreateAsync(NewTodo request, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var item = new TodoItem
        {
            Title = NormalizeTitle(request.Title),
            Description = NullIfBlank(request.Description),
            Priority = request.Priority,
            CategoryId = request.CategoryId,
            DueDate = request.DueDate,
            CustomerSourceId = request.CustomerSourceId,
            CustomerName = NullIfBlank(request.CustomerName),
            CreatedAt = now,
            UpdatedAt = now,
        };
        await repository.AddAsync(item, ct);
        return item;
    }

    /// <summary>Saves edits. The caller passes a (possibly detached) item whose Id already exists.</summary>
    public async Task UpdateAsync(TodoItem item, CancellationToken ct = default)
    {
        var existing = await RequireAsync(item.Id, ct);
        existing.Title = NormalizeTitle(item.Title);
        existing.Description = NullIfBlank(item.Description);
        existing.Priority = item.Priority;
        existing.CategoryId = item.CategoryId;
        existing.DueDate = item.DueDate;
        existing.CustomerSourceId = item.CustomerSourceId;
        existing.CustomerName = NullIfBlank(item.CustomerName);
        ApplyStatus(existing, item.Status);
        existing.UpdatedAt = clock.GetUtcNow();
        await repository.UpdateAsync(existing, ct);
    }

    public async Task SetStatusAsync(Guid id, TodoStatus status, CancellationToken ct = default)
    {
        var item = await RequireAsync(id, ct);
        ApplyStatus(item, status);
        item.UpdatedAt = clock.GetUtcNow();
        await repository.UpdateAsync(item, ct);
    }

    /// <summary>Soft delete: the row stays and can be restored from the Trash view.</summary>
    public Task DeleteAsync(Guid id, CancellationToken ct = default) => SetDeletedAsync(id, true, ct);

    public Task RestoreAsync(Guid id, CancellationToken ct = default) => SetDeletedAsync(id, false, ct);

    private async Task SetDeletedAsync(Guid id, bool deleted, CancellationToken ct)
    {
        var item = await RequireAsync(id, ct);
        item.IsDeleted = deleted;
        item.UpdatedAt = clock.GetUtcNow();
        await repository.UpdateAsync(item, ct);
    }

    private void ApplyStatus(TodoItem item, TodoStatus status)
    {
        if (status == TodoStatus.Done && item.Status != TodoStatus.Done)
            item.CompletedAt = clock.GetUtcNow();
        else if (status != TodoStatus.Done)
            item.CompletedAt = null;
        item.Status = status;
    }

    private async Task<TodoItem> RequireAsync(Guid id, CancellationToken ct) =>
        await repository.GetAsync(id, ct) ?? throw new CatToolBoxNotFoundException("Err.TodoNotFound", $"Todo {id} was not found.");

    internal static string NormalizeTitle(string? title)
    {
        var trimmed = title?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new CatToolBoxValidationException("Err.TitleBlank", "Title must not be empty.");
        if (trimmed.Length > MaxTitleLength)
            throw new CatToolBoxValidationException("Err.TitleTooLong", $"Title must not exceed {MaxTitleLength} characters.", MaxTitleLength);
        return trimmed;
    }

    internal static string? NullIfBlank(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
