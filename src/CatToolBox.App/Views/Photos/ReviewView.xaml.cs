using System.Windows;
using System.Windows.Controls;
using CatToolBox.App.ViewModels.Photos;

namespace CatToolBox.App.Views.Photos;

public partial class ReviewView : UserControl
{
    public ReviewView() => InitializeComponent();

    private void OnOpenPhoto(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ReviewItem { IsMissing: false } item })
            new PhotoViewerWindow(item.Path) { Owner = Window.GetWindow(this) }.ShowDialog();
    }
}
