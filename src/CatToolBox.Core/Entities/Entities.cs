using CatToolBox.Core.Enums;

namespace CatToolBox.Core.Entities;

public sealed class TodoItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public Priority Priority { get; set; } = Priority.Normal;
    public TodoStatus Status { get; set; } = TodoStatus.Todo;

    public Guid? CategoryId { get; set; }
    public Category? Category { get; set; }

    public DateTimeOffset? DueDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Soft delete flag. Deleted todos live in the "Trash" view and can be restored.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Where the customer came from (LINE, phone, ...). User-managed list; null = not set.</summary>
    public Guid? CustomerSourceId { get; set; }
    public CustomerSource? CustomerSource { get; set; }
    public string? CustomerName { get; set; }
}

public sealed class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string ColorHex { get; set; } = "#5B8DEF";
    public int SortOrder { get; set; }
    public bool IsDefault { get; set; }
}

/// <summary>
/// A customer source the user can pick on a todo (LINE, phone, ...). The list is editable: add, rename, delete.
/// Deleting one leaves its todos without a source. 客戶來源：使用者可新增、改名、刪除。
/// </summary>
public sealed class CustomerSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsDefault { get; set; }
}

/// <summary>Fixed ids of the sources seeded on first run.</summary>
public static class DefaultCustomerSources
{
    public static readonly Guid LineId = new("5c1b8f2e-0000-4000-8000-000000000001");
    public static readonly Guid PhoneId = new("5c1b8f2e-0000-4000-8000-000000000002");
    public static readonly Guid EmailId = new("5c1b8f2e-0000-4000-8000-000000000003");
    public static readonly Guid OtherId = new("5c1b8f2e-0000-4000-8000-000000000004");
}
