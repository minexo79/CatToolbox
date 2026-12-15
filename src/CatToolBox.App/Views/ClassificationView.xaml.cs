using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.ViewModels;

namespace CatToolBox.App.Views;

/// <summary>
/// Categories and customer sources on one page. Each list has a command bar (Add / Edit / Delete); Add and Edit
/// (also a double click on a row) open <see cref="ItemEditDialog"/>, which feeds the existing view models' commands.
/// </summary>
public partial class ClassificationView : UserControl
{
    public ClassificationView() => InitializeComponent();

    private ClassificationViewModel Vm => (ClassificationViewModel)DataContext;
    private static string Tr(string key) => Translator.Instance.Get(key);

    // ---- categories ----------------------------------------------------------------------------------------------

    private async void OnAddCategory(object sender, RoutedEventArgs e)
    {
        var vm = Vm.Categories;
        await ShowDialogAsync(vm, new ItemEditDialog(Tr("Cat.AddTitle"), "", vm.NewColor), async (name, color) =>
        {
            vm.NewName = name;
            vm.NewColor = color ?? vm.NewColor;
            await vm.AddCommand.ExecuteAsync(null);
            return vm.ErrorMessage;
        });
    }

    private async void OnEditCategory(object sender, RoutedEventArgs e) => await EditCategoryAsync();

    private async void OnCategoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (HitRow(CategoryList, e))
            await EditCategoryAsync();
    }

    private async Task EditCategoryAsync()
    {
        var vm = Vm.Categories;
        if (vm.Selected is null)
            return;

        await ShowDialogAsync(vm, new ItemEditDialog(Tr("Cat.EditTitle"), vm.EditName, vm.EditColor), async (name, color) =>
        {
            vm.EditName = name;
            vm.EditColor = color ?? vm.EditColor;
            await vm.SaveCommand.ExecuteAsync(null);
            return vm.ErrorMessage;
        });
    }

    // ---- customer sources ----------------------------------------------------------------------------------------

    private async void OnAddSource(object sender, RoutedEventArgs e)
    {
        var vm = Vm.Sources;
        await ShowDialogAsync(vm, new ItemEditDialog(Tr("Src.AddTitle"), "", null), async (name, _) =>
        {
            vm.NewName = name;
            await vm.AddCommand.ExecuteAsync(null);
            return vm.ErrorMessage;
        });
    }

    private async void OnEditSource(object sender, RoutedEventArgs e) => await EditSourceAsync();

    private async void OnSourceDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (HitRow(SourceList, e))
            await EditSourceAsync();
    }

    private async Task EditSourceAsync()
    {
        var vm = Vm.Sources;
        if (vm.Selected is null)
            return;

        await ShowDialogAsync(vm, new ItemEditDialog(Tr("Src.EditTitle"), vm.EditName, null), async (name, _) =>
        {
            vm.EditName = name;
            await vm.SaveCommand.ExecuteAsync(null);
            return vm.ErrorMessage;
        });
    }

    /// <summary>Shows the popup; its errors are shown inside it, so the page-level error line is cleared afterwards.</summary>
    private static async Task ShowDialogAsync(ViewModelBase vm, ItemEditDialog dialog, Func<string, string?, Task<string?>> submit)
    {
        try { await dialog.ShowAsync(submit); }
        finally { vm.ErrorMessage = null; }
    }

    /// <summary>True when the double click landed on a row (not on the empty part of the list).</summary>
    private static bool HitRow(ListBox list, MouseButtonEventArgs e) =>
        e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(list, source) is ListBoxItem;
}

