using CatToolBox.Core.Enums;

namespace CatToolBox.Core.Riserbot;

/// <summary>One open todo as it is sent to the Pi. <see cref="DueMs"/> is Unix milliseconds, null when there is no due date.</summary>
public sealed record TodoPushItem(string Title, Priority Priority, bool InProgress, long? DueMs);

/// <summary>What one push to the Pi contains: the open todos, most urgent first.</summary>
public sealed record TodoSnapshot(IReadOnlyList<TodoPushItem> Todos);

public interface ITodoFeed
{
    /// <summary>Null until the first load has finished, so an empty list never replaces the Pi's list by accident.</summary>
    TodoSnapshot? Snapshot();
    event EventHandler? Changed;
}
