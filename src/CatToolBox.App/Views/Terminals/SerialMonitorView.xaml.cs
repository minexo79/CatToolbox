using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CatToolBox.App.ViewModels.Terminals;
using Microsoft.Win32;

namespace CatToolBox.App.Views.Terminals;

public partial class SerialMonitorView : UserControl
{
    private INotifyCollectionChanged? _rows;
    private bool _scrollQueued;

    public SerialMonitorView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private SerialMonitorViewModel? Model => DataContext as SerialMonitorViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // an extra window already names itself in its title bar
        PageTitle.Visibility = Window.GetWindow(this) is TerminalWindow ? Visibility.Collapsed : Visibility.Visible;
        if (Model is not { } model) return;
        model.PickSavePath = PickSavePath;
        _rows = model.VisibleRows;
        _rows.CollectionChanged += OnRowsChanged;
        ScrollToEnd();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_rows is not null) _rows.CollectionChanged -= OnRowsChanged;
        _rows = null;
    }

    // New rows arrive in bursts; one scroll per burst keeps the list light.
    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_scrollQueued || Model is not { AutoScroll: true }) return;
        _scrollQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _scrollQueued = false;
            ScrollToEnd();
        });
    }

    private void ScrollToEnd()
    {
        if (Model is { AutoScroll: true } && List.Items.Count > 0)
            List.ScrollIntoView(List.Items[^1]);
    }

    private string? PickSavePath()
    {
        var dialog = new SaveFileDialog
        {
            Title = Localization.Translator.Instance.Get("Terminal.Save.Title"),
            Filter = Localization.Translator.Instance.Get("Terminal.Save.Filter"),
            FileName = $"serial-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
