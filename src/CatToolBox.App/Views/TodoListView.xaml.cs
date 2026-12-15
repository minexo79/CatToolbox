using System.Windows;
using System.Windows.Controls;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;

namespace CatToolBox.App.Views;

public partial class TodoListView : UserControl
{
    private TodoItem? _menuItem;

    public TodoListView() => InitializeComponent();

    private void OnAddTitleKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Return && Vm?.QuickAdd.AddCommand.CanExecute(null) == true)
        {
            Vm.QuickAdd.AddCommand.Execute(null);
            e.Handled = true;
        }
    }

    private TodoListViewModel? Vm => DataContext as TodoListViewModel;

    /// <summary>The row menu is shared by every row: remember which row it opened on and (re)fill the choice submenus.</summary>
    private void OnRowMenuOpened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        _menuItem = (menu.PlacementTarget as FrameworkElement)?.DataContext as TodoItem;
        if (Vm is null)
            return;

        foreach (MenuItem top in menu.Items.OfType<MenuItem>())
        {
            switch (top.Tag as string)
            {
                case "priority": top.ItemsSource = Choices.Priorities; break;
                case "category": top.ItemsSource = Vm.Catalog.Options; break;
                case "source": top.ItemsSource = Vm.Sources.Options; break;
            }
        }
    }

    private void OnMenuDone(object sender, RoutedEventArgs e)
    {
        if (_menuItem is not null)
            Vm?.ToggleDoneCommand.Execute(_menuItem);
    }

    private void OnMenuDelete(object sender, RoutedEventArgs e)
    {
        if (_menuItem is not null)
            Vm?.DeleteCommand.Execute(_menuItem);
    }

    private async void OnMenuChoice(object sender, RoutedEventArgs e)
    {
        if (_menuItem is null || Vm is null || sender is not MenuItem choice)
            return;
        var kind = (ItemsControl.ItemsControlFromItemContainer(choice) as MenuItem)?.Tag as string;
        switch (choice.DataContext)
        {
            case Option<Priority> p when kind == "priority":
                await Vm.SetPriorityAsync(_menuItem, p.Value);
                break;
            case CategoryOption c when kind == "category":
                await Vm.SetCategoryAsync(_menuItem, c.Id);
                break;
            case SourceOption s when kind == "source":
                await Vm.SetSourceAsync(_menuItem, s.Id);
                break;
        }
    }
}
