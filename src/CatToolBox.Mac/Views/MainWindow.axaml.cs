using Avalonia.Controls;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Mac.Platform;

namespace CatToolBox.Mac.Views;

/// <summary>The main window: the sidebar follows <see cref="MainViewModel.CurrentPage"/> both ways; closing is decided by <see cref="MacShell"/>.</summary>
public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    public MainWindow(MainViewModel viewModel, MacShell shell) : this()
    {
        DataContext = viewModel;
        shell.Attach(this);
        Select(viewModel.CurrentPage);
        Nav.SelectionChanged += (_, _) =>
        {
            if (Nav.SelectedItem is ListBoxItem { Tag: string tag } && Enum.TryParse<AppPage>(tag, out var page))
                viewModel.CurrentPage = page;
        };
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentPage))
                Select(viewModel.CurrentPage);
        };
    }

    private void Select(AppPage page) =>
        Nav.SelectedItem = Nav.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string?)i.Tag == page.ToString());
}
