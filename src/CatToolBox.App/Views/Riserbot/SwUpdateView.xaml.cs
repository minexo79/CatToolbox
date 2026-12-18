using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.App.Views.Riserbot;

public partial class SwUpdateView : UserControl
{
    public SwUpdateView() => InitializeComponent();

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is SwUpdateViewModel old)
            old.Log.CollectionChanged -= OnLogChanged;
        if (e.NewValue is SwUpdateViewModel vm)
            vm.Log.CollectionChanged += OnLogChanged;
    }

    // A new line scrolls the list to it, so the newest report is always the one in view.
    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScrollToEnd();

    // The list was hidden while lines arrived: show the end when it is opened.
    private void OnLogExpanded(object sender, RoutedEventArgs e) => ScrollToEnd();

    private void ScrollToEnd()
    {
        if (LogList.Items.Count > 0)
            Dispatcher.BeginInvoke(() => LogList.ScrollIntoView(LogList.Items[^1]), System.Windows.Threading.DispatcherPriority.Background);
    }
}
