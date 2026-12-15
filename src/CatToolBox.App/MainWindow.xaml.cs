using System.ComponentModel;
using System.Windows;
using ModernWpf.Controls;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels;

namespace CatToolBox.App;

/// <summary>
/// The main window. Its only code is the glue between ModernWpf's <see cref="NavigationView"/> and
/// <see cref="MainViewModel.CurrentPage"/> (which stays the single source of truth), plus close-to-tray:
///   user selects a menu item or the built-in Settings item → CurrentPage changes
///   CurrentPage changes from code (toast click, tray menu)  → the matching item becomes selected
///   language switches → the built-in Settings item is relabelled (the library cannot follow our language itself)
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly MainWindowController _controller;

    public MainWindow(MainViewModel viewModel, MainWindowController controller)
    {
        InitializeComponent();
        DataContext = viewModel;
        _viewModel = viewModel;
        _controller = controller;
        controller.Attach(this);

        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentPage))
                SelectCurrentPage();
        };
        Translator.Instance.LanguageChanged += (_, _) => RelabelSettingsItem();

        RelabelSettingsItem();
        SelectCurrentPage();
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        _viewModel.CurrentPage = args.IsSettingsSelected
            ? AppPage.Settings
            : args.SelectedItemContainer?.Tag is AppPage page ? page : _viewModel.CurrentPage;
    }

    private void SelectCurrentPage()
    {
        object? target = _viewModel.CurrentPage == AppPage.Settings
            ? Nav.SettingsItem
            : Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag is AppPage p && p == _viewModel.CurrentPage);

        if (target is not null && !ReferenceEquals(Nav.SelectedItem, target))
            Nav.SelectedItem = target;
    }

    private void RelabelSettingsItem()
    {
        if (Nav.SettingsItem is NavigationViewItem settings)
            settings.Content = Translator.Instance.Get("Nav.Settings");
    }

    // Closing hides to the tray when enabled; the controller decides.
    protected override void OnClosing(CancelEventArgs e)
    {
        _controller.HandleClosing(e);
        base.OnClosing(e);
    }
}
