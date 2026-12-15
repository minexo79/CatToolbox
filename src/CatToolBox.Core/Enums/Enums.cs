namespace CatToolBox.Core.Enums;

/// <summary>How important a todo is. Higher value = more urgent (used for sorting).</summary>
public enum Priority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3,
}

public enum TodoStatus
{
    Todo,
    InProgress,
    Done,
    Archived,
}

/// <summary>Which slice of the todo list to show.</summary>
public enum TodoView
{
    Open,
    Done,
    All,
    Trash,
}
