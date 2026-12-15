using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>Customer source management: add, rename the selected one, delete. The shared catalog is reloaded after each change.</summary>
public sealed partial class CustomerSourcesViewModel(CustomerSourceService service, CustomerSourceCatalog catalog, IMessenger messenger) : ViewModelBase
{
    public CustomerSourceCatalog Catalog => catalog;

    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private CustomerSource? _selected;
    [ObservableProperty] private string _editName = "";

    partial void OnSelectedChanged(CustomerSource? value)
    {
        EditName = value?.Name ?? "";
        SaveCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private Task AddAsync() => RunAsync(async () =>
    {
        await service.AddAsync(NewName);
        NewName = "";
        await catalog.ReloadAsync();
    });

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task SaveAsync() => RunAsync(async () =>
    {
        await service.UpdateAsync(Selected!.Id, EditName);
        await catalog.ReloadAsync();
        messenger.Send(new TodoChanged()); // lists show the source name
    });

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task DeleteAsync() => RunAsync(async () =>
    {
        await service.DeleteAsync(Selected!.Id);
        await catalog.ReloadAsync();
        messenger.Send(new TodoChanged()); // todos that used it have no source now
    });
}
