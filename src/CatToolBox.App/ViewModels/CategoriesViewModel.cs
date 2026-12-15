using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>Category management: add, rename/recolour the selected one, delete. The shared catalog is reloaded after each change.</summary>
public sealed partial class CategoriesViewModel(CategoryService service, CategoryCatalog catalog, IMessenger messenger) : ViewModelBase
{
    public CategoryCatalog Catalog => catalog;

    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _newColor = "#5B8DEF";
    [ObservableProperty] private Category? _selected;
    [ObservableProperty] private string _editName = "";
    [ObservableProperty] private string _editColor = "#5B8DEF";

    partial void OnSelectedChanged(Category? value)
    {
        EditName = value?.Name ?? "";
        EditColor = value?.ColorHex ?? "#5B8DEF";
        SaveCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private Task AddAsync() => RunAsync(async () =>
    {
        await service.AddAsync(NewName, NewColor);
        NewName = "";
        await catalog.ReloadAsync();
    });

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task SaveAsync() => RunAsync(async () =>
    {
        await service.UpdateAsync(Selected!.Id, EditName, EditColor);
        await catalog.ReloadAsync();
    });

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task DeleteAsync() => RunAsync(async () =>
    {
        await service.DeleteAsync(Selected!.Id);
        await catalog.ReloadAsync();
        messenger.Send(new TodoChanged()); // todos that used it are now uncategorised
    });
}
