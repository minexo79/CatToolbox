using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CatToolBox.App.ViewModels;

namespace CatToolBox.Mac.Views;

/// <summary>Manages categories and message sources through the shared catalogs and commands.</summary>
public partial class ClassificationView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="ClassificationView"/> class.</summary>
    public ClassificationView() => InitializeComponent();

    private ClassificationViewModel Model => (ClassificationViewModel)DataContext!;

    private async void OnAddCategory(object? sender, RoutedEventArgs e) => await ShowCategoryAsync(edit: false);
    private async void OnEditCategory(object? sender, RoutedEventArgs e) => await ShowCategoryAsync(edit: true);
    private async void OnAddSource(object? sender, RoutedEventArgs e) => await ShowSourceAsync(edit: false);
    private async void OnEditSource(object? sender, RoutedEventArgs e) => await ShowSourceAsync(edit: true);

    private async void OnCategoryDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (HitRow(e))
            await ShowCategoryAsync(edit: true);
    }

    private async void OnSourceDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (HitRow(e))
            await ShowSourceAsync(edit: true);
    }

    // A double click in empty list space must not open the previously selected item.
    private static bool HitRow(TappedEventArgs e) =>
        e.Source is Visual source && source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null;

    private Task ShowCategoryAsync(bool edit)
    {
        var vm = Model.Categories;
        return ShowAsync(vm, edit ? "Cat.EditTitle" : "Cat.AddTitle", edit ? vm.EditName : "",
            edit ? vm.EditColor : vm.NewColor, (name, color) =>
            {
                if (edit)
                {
                    vm.EditName = name;
                    vm.EditColor = color!;
                    return vm.SaveCommand.ExecuteAsync(null);
                }
                vm.NewName = name;
                vm.NewColor = color!;
                return vm.AddCommand.ExecuteAsync(null);
            });
    }

    private Task ShowSourceAsync(bool edit)
    {
        var vm = Model.Sources;
        return ShowAsync(vm, edit ? "Src.EditTitle" : "Src.AddTitle", edit ? vm.EditName : "", null, (name, _) =>
        {
            if (edit)
            {
                vm.EditName = name;
                return vm.SaveCommand.ExecuteAsync(null);
            }
            vm.NewName = name;
            return vm.AddCommand.ExecuteAsync(null);
        });
    }

    private async Task ShowAsync(ViewModelBase model, string titleKey, string name, string? color, Func<string, string?, Task> submit)
    {
        var owner = (Window)TopLevel.GetTopLevel(this)!;
        try
        {
            await new ItemEditDialog().ShowAsync(owner, titleKey, name, color, async (text, hex) =>
            {
                await submit(text, hex);
                return model.ErrorMessage;
            });
        }
        finally
        {
            // Validation belongs to this dialog, not the status bar once the user has left it.
            model.ErrorMessage = null;
        }
    }
}
