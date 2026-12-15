using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.App.ViewModels;

/// <summary>Owns navigation only: which page is showing (the sidebar sets <see cref="CurrentPage"/> directly), plus loading every page once at startup.</summary>
public sealed partial class MainViewModel : ObservableObject, IRecipient<NavigateRequest>
{
    private readonly CategoryCatalog _catalog;
    private readonly CustomerSourceCatalog _sourceCatalog;
    private readonly IUiDispatcher _ui;

    public MainViewModel(
        HomeViewModel home, TodoListViewModel todos, CategoriesViewModel categories, CustomerSourcesViewModel sources,
        SettingsViewModel settings,
        MatchesViewModel alerts, ApifySettingsViewModel alertSettings, RiserbotViewModel riserbot, LauncherViewModel launcher,
        RiserbotSettingsViewModel riserbotSettings, SerialMonitorViewModel serialMonitor, TextConsoleViewModel textConsole, LogViewModel log, CategoryCatalog catalog, CustomerSourceCatalog sourceCatalog, IMessenger messenger, IUiDispatcher ui)
    {
        Home = home;
        Todos = todos;
        Categories = categories;
        Sources = sources;
        Classification = new ClassificationViewModel(categories, sources);
        Settings = settings;
        SettingsPage = new SettingsPageViewModel(settings, alertSettings, riserbotSettings);
        Riserbot = riserbot;
        Launcher = launcher;
        Alerts = alerts;
        SerialMonitor = serialMonitor;
        TextConsole = textConsole;
        Log = log;
        About = new AboutViewModel();
        StatusBar = new StatusBarViewModel(alerts, todos, categories, sources,
            new Dictionary<AppPage, IPageStatus> { [AppPage.SerialMonitor] = serialMonitor, [AppPage.TextConsole] = textConsole });
        _catalog = catalog;
        _sourceCatalog = sourceCatalog;
        _ui = ui;
        messenger.Register(this);
    }

    public HomeViewModel Home { get; }
    public TodoListViewModel Todos { get; }
    public CategoriesViewModel Categories { get; }
    public CustomerSourcesViewModel Sources { get; }
    public ClassificationViewModel Classification { get; }
    public SettingsViewModel Settings { get; }
    public SettingsPageViewModel SettingsPage { get; }
    public MatchesViewModel Alerts { get; }
    public RiserbotViewModel Riserbot { get; }
    public LauncherViewModel Launcher { get; }
    public SerialMonitorViewModel SerialMonitor { get; }
    public TextConsoleViewModel TextConsole { get; }
    public LogViewModel Log { get; }
    public AboutViewModel About { get; }
    public StatusBarViewModel StatusBar { get; }

    partial void OnCurrentPageChanged(AppPage value) => StatusBar.SetPage(value);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentViewModel))]
    private AppPage _currentPage = AppPage.Home;

    public object CurrentViewModel => CurrentPage switch
    {
        AppPage.Todos => Todos,
        AppPage.Categories => Classification,
        AppPage.Settings => SettingsPage,
        AppPage.Apify => Alerts,
        AppPage.Riserbot => Riserbot,
        AppPage.Launcher => Launcher,
        AppPage.SerialMonitor => SerialMonitor,
        AppPage.TextConsole => TextConsole,
        AppPage.Log => Log,
        AppPage.About => About,
        _ => Home,
    };

    public void Receive(NavigateRequest message) => _ui.Post(() => CurrentPage = message.Page);

    /// <summary>Loads categories and customer sources first (every page needs them), then the pages.</summary>
    public async Task InitializeAsync()
    {
        await _catalog.ReloadAsync();
        await _sourceCatalog.ReloadAsync();
        await Todos.ReloadAsync();
        await Home.ReloadAsync();
        Settings.Load();
    }
}
