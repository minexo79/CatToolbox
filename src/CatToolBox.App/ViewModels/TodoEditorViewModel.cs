using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// Edits ONE todo. Flow: <see cref="Load"/> copies the todo into editable fields →
/// Save writes it through <see cref="TodoService"/> and closes; Cancel restores the fields and closes.
/// A rejected save (e.g. empty title) stays open and shows the error.
/// </summary>
public sealed partial class TodoEditorViewModel(
    TodoService todos, CategoryCatalog catalog, MessageSourceCatalog sources, IMessenger messenger) : ViewModelBase
{
    private TodoItem? _source;

    public CategoryCatalog Catalog => catalog;
    public MessageSourceCatalog Sources => sources;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string? _description;
    [ObservableProperty] private Priority _priority = Priority.Normal;
    [ObservableProperty] private TodoStatus _status = TodoStatus.Todo;
    [ObservableProperty] private Guid? _categoryId;
    [ObservableProperty] private DateTime? _dueDate;
    [ObservableProperty] private Guid? _messageSourceId;
    [ObservableProperty] private string? _note;

    /// <summary>Starts editing <paramref name="item"/>; null closes the editor.</summary>
    public void Load(TodoItem? item)
    {
        _source = item;
        ErrorMessage = null;
        IsOpen = item is not null;
        if (item is null)
            return;

        Title = item.Title;
        Description = item.Description;
        Priority = item.Priority;
        Status = item.Status;
        CategoryId = item.CategoryId;
        DueDate = item.DueDate?.LocalDateTime.Date;
        MessageSourceId = item.MessageSourceId;
        Note = item.Note;
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (_source is null)
            return;

        await todos.UpdateAsync(new TodoItem
        {
            Id = _source.Id,
            Title = Title,
            Description = Description,
            Priority = Priority,
            Status = Status,
            CategoryId = CategoryId,
            DueDate = DateInput.ToLocalMidnight(DueDate),
            MessageSourceId = MessageSourceId,
            Note = Note,
        });
        IsOpen = false;
        messenger.Send(new TodoChanged());
    });

    [RelayCommand]
    private void Cancel()
    {
        Load(_source);   // put the fields back to what is stored
        IsOpen = false;
    }
}
