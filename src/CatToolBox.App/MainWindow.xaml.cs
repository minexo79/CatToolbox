using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AdonisUI.Controls;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels;

namespace CatToolBox.App;

/// <summary>
/// The main window. The sidebar (a ListBox) is bound to <see cref="MainViewModel.CurrentPage"/>, which stays the single
/// source of truth; the only code here keeps one page selected at all times and closes to the tray.
/// </summary>
public partial class MainWindow : AdonisWindow
{
    private readonly MainViewModel _viewModel;
    private readonly MainWindowController _controller;

    public MainWindow(MainViewModel viewModel, MainWindowController controller)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _controller = controller;
        DataContext = viewModel;
        controller.Attach(this);
    }

    // Ctrl+click on the selected entry would leave a ListBox with nothing selected: select the current page again.
    private void OnNavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is null)
            Nav.SetCurrentValue(Selector.SelectedValueProperty, _viewModel.CurrentPage);
    }

    // Closing hides to the tray when enabled; the controller decides.
    protected override void OnClosing(CancelEventArgs e)
    {
        _controller.HandleClosing(e);
        base.OnClosing(e);
    }
}
