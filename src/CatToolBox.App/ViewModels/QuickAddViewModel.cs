using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// The "type a title and press Enter" row. Manual entry is also how LINE items are captured:
/// pick the customer source "LINE" and optionally a customer name. Creates the todo directly.
/// </summary>
public sealed partial class QuickAddViewModel(
    TodoService todos, CategoryCatalog catalog, CustomerSourceCatalog sources, IMessenger messenger) : ViewModelBase
{
    public CategoryCatalog Catalog => catalog;
    public CustomerSourceCatalog Sources => sources;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _title = "";

    [ObservableProperty] private string? _description;
    [ObservableProperty] private Priority _priority = Priority.Normal;
    [ObservableProperty] private TodoStatus _status = TodoStatus.Todo;
    [ObservableProperty] private Guid? _categoryId;
    [ObservableProperty] private DateTime? _dueDate;
    [ObservableProperty] private Guid? _customerSourceId;
    [ObservableProperty] private string _customerName = "";
    [ObservableProperty] private bool _isOpen;

    private bool CanAdd() => !string.IsNullOrWhiteSpace(Title);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private Task AddAsync() => RunAsync(async () =>
    {
        var created = await todos.CreateAsync(new NewTodo(Title, Description, Priority, CategoryId,
            DateInput.ToLocalMidnight(DueDate), CustomerSourceId, CustomerName));
        if (Status != TodoStatus.Todo)
            await todos.SetStatusAsync(created.Id, Status);
        Reset();
        messenger.Send(new TodoChanged());
    });

    /// <summary>Clears the form back to its defaults (after an add, or when the user cancels).</summary>
    [RelayCommand]
    private void Cancel() => Reset();

    /// <summary>Opens the add panel (the list closes the editor when this happens).</summary>
    [RelayCommand]
    private void Open() => IsOpen = true;

    private void Reset()
    {
        IsOpen = false;
        Title = "";
        Description = null;
        Priority = Priority.Normal;
        Status = TodoStatus.Todo;
        CategoryId = null;
        DueDate = null;
        CustomerSourceId = null;
        CustomerName = "";
    }
}
