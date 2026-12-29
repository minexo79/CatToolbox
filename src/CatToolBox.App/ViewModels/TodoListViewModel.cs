using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// One entry of the category filter. The "all" and "uncategorised" entries carry a dictionary key and relabel themselves
/// when the language changes (so the list and an open editor are left alone); real categories show their own name.
/// </summary>
public sealed class CategoryFilterOption : ObservableObject
{
    private readonly string _text;
    private readonly bool _isKey;

    public CategoryFilterOption(Guid? id, bool uncategorized, string text, bool isKey)
    {
        Id = id;
        Uncategorized = uncategorized;
        _text = text;
        _isKey = isKey;
        if (isKey)
            Translator.Instance.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Name));
    }

    public Guid? Id { get; }
    public bool Uncategorized { get; }
    public string Name => _isKey ? Translator.Instance.Get(_text) : _text;
}

/// <summary>
/// The todo list: filters + the rows + done/delete/restore. Creating is <see cref="QuickAddViewModel"/>,
/// editing is <see cref="TodoEditorViewModel"/>. Every filter change reloads; a version counter drops stale results.
/// </summary>
public sealed partial class TodoListViewModel : ViewModelBase, IRecipient<TodoChanged>
{
    private readonly TodoService _todos;
    private readonly CategoryCatalog _catalog;
    private readonly IMessenger _messenger;
    private readonly IUiDispatcher _ui;
    private int _version;
    private Guid? _lastDeletedId;
    private Task _pending = Task.CompletedTask;
    private bool _rebuildingFilters;

    public TodoListViewModel(TodoService todos, CategoryCatalog catalog, QuickAddViewModel quickAdd,
        TodoEditorViewModel editor, IMessenger messenger, IUiDispatcher ui, ISettingsService settings)
    {
        _isTableLayout = settings.Current.TodoLayout == TodoLayout.Table;
        settings.Changed += (_, _) => ui.Post(() => IsTableLayout = settings.Current.TodoLayout == TodoLayout.Table);
        _todos = todos;
        _catalog = catalog;
        _messenger = messenger;
        _ui = ui;
        QuickAdd = quickAdd;
        Editor = editor;
        quickAdd.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(QuickAddViewModel.IsOpen) && quickAdd.IsOpen)
                Selected = null;
        };
        _categoryFilter = AllCategories();

        RebuildCategoryFilters();
        catalog.Items.CollectionChanged += (_, _) => RebuildCategoryFilters();
        messenger.Register<TodoChanged>(this);
    }

    public QuickAddViewModel QuickAdd { get; }
    public TodoEditorViewModel Editor { get; }
    public ObservableCollection<TodoItem> Items { get; } = [];
    public ObservableCollection<CategoryFilterOption> CategoryFilters { get; } = [];

    /// <summary>True when the settings ask for the table; false shows cards. Follows the setting live.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCardLayout))] private bool _isTableLayout;
    public bool IsCardLayout => !IsTableLayout;

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private TodoView _selectedView = TodoView.Open;
    [ObservableProperty] private Priority? _priorityFilter;
    [ObservableProperty] private CategoryFilterOption _categoryFilter;
    [ObservableProperty] private TodoItem? _selected;

    partial void OnSearchTextChanged(string value) => Refresh();
    partial void OnSelectedViewChanged(TodoView value) => Refresh();
    partial void OnPriorityFilterChanged(Priority? value) => Refresh();
    partial void OnCategoryFilterChanged(CategoryFilterOption value)
    {
        if (!_rebuildingFilters)
            Refresh();
    }
    partial void OnSelectedChanged(TodoItem? value)
    {
        if (value is not null)
            QuickAdd.IsOpen = false;   // the add panel and the editor share one column
        Editor.Load(value);
    }

    /// <summary>Completes when the most recent reload has finished (used by tests).</summary>
    public Task WhenIdle => _pending;

    public void Receive(TodoChanged message) => _ui.Post(Refresh);

    private void Refresh() => _pending = ReloadAsync();

    /// <summary>Opens one todo's details. The filters go back to the default view first, so that they cannot hide it.</summary>
    public void Open(Guid id)
    {
        SearchText = "";
        SelectedView = TodoView.Open;
        PriorityFilter = null;
        CategoryFilter = CategoryFilters[0];
        _pending = OpenAsync(id);
    }

    private async Task OpenAsync(Guid id)
    {
        await ReloadAsync();
        Selected = Items.FirstOrDefault(item => item.Id == id);
    }

    public async Task ReloadAsync()
    {
        var version = ++_version;
        var filter = new TodoFilter(
            SearchText, SelectedView, PriorityFilter,
            CategoryFilter.Id, CategoryFilter.Uncategorized);

        var list = await _todos.ListAsync(filter);
        if (version != _version)
            return; // a newer reload is already on its way

        Selected = null; // closes the editor; the old row object is stale now
        Items.Clear();
        foreach (var item in list)
            Items.Add(item);
    }

    [RelayCommand]
    private Task ToggleDoneAsync(TodoItem item) => RunAsync(async () =>
    {
        await _todos.SetStatusAsync(item.Id, item.Status == TodoStatus.Done ? TodoStatus.Todo : TodoStatus.Done);
        _messenger.Send(new TodoChanged());
    });

    [RelayCommand]
    private Task DeleteAsync(TodoItem item) => RunAsync(async () =>
    {
        await _todos.DeleteAsync(item.Id);
        _lastDeletedId = item.Id;
        UndoDeleteCommand.NotifyCanExecuteChanged();
        _messenger.Send(new TodoChanged());
    });

    [RelayCommand]
    private Task RestoreAsync(TodoItem item) => RunAsync(async () =>
    {
        await _todos.RestoreAsync(item.Id);
        _messenger.Send(new TodoChanged());
    });

    // ---- right-click menu: change one field of a row (everything except the due date) -------------------------------

    public CategoryCatalog Catalog => _catalog;
    public MessageSourceCatalog Sources => QuickAdd.Sources;

    public Task SetPriorityAsync(TodoItem item, Priority priority) => UpdateFieldAsync(item, c => c.Priority = priority);
    public Task SetCategoryAsync(TodoItem item, Guid? categoryId) => UpdateFieldAsync(item, c => c.CategoryId = categoryId);
    public Task SetSourceAsync(TodoItem item, Guid? sourceId) => UpdateFieldAsync(item, c => c.MessageSourceId = sourceId);

    private Task UpdateFieldAsync(TodoItem item, Action<TodoItem> change) => RunAsync(async () =>
    {
        var copy = new TodoItem
        {
            Id = item.Id,
            Title = item.Title,
            Description = item.Description,
            Priority = item.Priority,
            Status = item.Status,
            CategoryId = item.CategoryId,
            DueDate = item.DueDate,
            MessageSourceId = item.MessageSourceId,
            Note = item.Note,
        };
        change(copy);
        await _todos.UpdateAsync(copy);
        _messenger.Send(new TodoChanged());
    });

    private bool CanUndoDelete() => _lastDeletedId is not null;

    [RelayCommand(CanExecute = nameof(CanUndoDelete))]
    private Task UndoDeleteAsync() => RunAsync(async () =>
    {
        await _todos.RestoreAsync(_lastDeletedId!.Value);
        _lastDeletedId = null;
        UndoDeleteCommand.NotifyCanExecuteChanged();
        _messenger.Send(new TodoChanged());
    });

    /// <summary>Refills the filter list from the catalog. The user's selection is kept (as the new matching entry) and the list only
    /// reloads when the selection really changed, e.g. the selected category was deleted.</summary>
    private void RebuildCategoryFilters()
    {
        var previous = CategoryFilter;
        CategoryFilters.Clear();
        CategoryFilters.Add(AllCategories());
        CategoryFilters.Add(NoCategory());
        foreach (var c in _catalog.Items)
            CategoryFilters.Add(new CategoryFilterOption(c.Id, false, c.Name, isKey: false));

        var selected = CategoryFilters.FirstOrDefault(o => previous.Id is not null && o.Id == previous.Id)
                       ?? (previous.Uncategorized ? CategoryFilters[1] : CategoryFilters[0]);

        _rebuildingFilters = true;
        CategoryFilter = selected;   // point the ComboBox at the new instance without triggering a reload
        _rebuildingFilters = false;

        if (selected.Id != previous.Id || selected.Uncategorized != previous.Uncategorized)
            Refresh();
    }

    private static CategoryFilterOption AllCategories() => new(null, false, "Filter.AllCategories", isKey: true);
    private static CategoryFilterOption NoCategory() => new(null, true, "Filter.NoCategory", isKey: true);
}
