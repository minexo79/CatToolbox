using System.Windows;
using System.Windows.Controls;
using CatToolBox.App.ViewModels.Photos;

namespace CatToolBox.App.Views.Photos;

public partial class PhotosView : UserControl
{
    public PhotosView() => InitializeComponent();

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && DataContext is PhotosViewModel vm && vm.ImportCommand.CanExecute(paths))
            vm.ImportCommand.Execute(paths);
    }
}
