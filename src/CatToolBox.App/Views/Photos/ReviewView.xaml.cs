using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CatToolBox.App.ViewModels.Photos;

namespace CatToolBox.App.Views.Photos;

public partial class ReviewView : UserControl
{
    public ReviewView() => InitializeComponent();

    // E keeps the shown shot, pressed again lets it go; the arrows walk the strip, wherever the focus is on this screen.
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not ReviewViewModel review || review.IsConfirming || Keyboard.Modifiers != ModifierKeys.None)
            return;
        switch (e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key)
        {
            case Key.E when !e.IsRepeat:
                if (review.ToggleCurrentCommand.CanExecute(null))
                    review.ToggleCurrentCommand.Execute(null);
                break;
            case Key.E:
                break;   // a held key must not flicker the tick
            case Key.Left:
                review.PreviousCommand.Execute(null);
                break;
            case Key.Right:
                review.NextCommand.Execute(null);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // The keys work as soon as the screen shows, without a click first.
    private void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            Dispatcher.BeginInvoke(() => Strip.Focus(), DispatcherPriority.Input);
    }

    private void OnStripSelection(object sender, SelectionChangedEventArgs e)
    {
        if (Strip.SelectedItem is { } item)
            Strip.ScrollIntoView(item);
    }

    private void OnOpenPhoto(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ReviewItem { IsMissing: false } item })
            new PhotoViewerWindow(item.Path) { Owner = Window.GetWindow(this) }.ShowDialog();
    }
}
