using CommunityToolkit.Mvvm.ComponentModel;

namespace CatToolBox.App.ViewModels;

/// <summary>The todo page: the list and the categories &amp; message sources management, as two tabs.</summary>
public sealed partial class TodoPageViewModel(TodoListViewModel todos, ClassificationViewModel classification) : ObservableObject
{
    public const int ListTab = 0;
    public const int ClassificationTab = 1;

    public TodoListViewModel Todos { get; } = todos;
    public ClassificationViewModel Classification { get; } = classification;

    [ObservableProperty]
    private int _selectedTab = ListTab;
}
