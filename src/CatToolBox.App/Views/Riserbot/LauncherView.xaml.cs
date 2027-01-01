using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.App.Views.Riserbot;

/// <summary>Cards can be dragged to another place; the order is saved at once.</summary>
public partial class LauncherView : UserControl
{
    private Point _pressed;
    private LauncherApp? _card;

    public LauncherView() => InitializeComponent();

    private static LauncherApp? CardAt(object source) =>
        source is DependencyObject element && ItemsControl.ContainerFromElement(null, element) is ListBoxItem { DataContext: LauncherApp app } ? app
        : source is FrameworkElement { DataContext: LauncherApp own } ? own : null;

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        _pressed = e.GetPosition(this);
        _card = CardAt(e.OriginalSource);
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (_card is not { } card || e.LeftButton != MouseButtonState.Pressed)
            return;
        var moved = e.GetPosition(this) - _pressed;
        // A shaky click is still a click.
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _card = null;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(LauncherApp), card), DragDropEffects.Move);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(LauncherApp)) && CardAt(e.OriginalSource) is not null ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DataContext is LauncherViewModel launcher && e.Data.GetData(typeof(LauncherApp)) is LauncherApp moved && CardAt(e.OriginalSource) is { } target)
            launcher.MoveTo(moved, target);
        e.Handled = true;
    }
}
