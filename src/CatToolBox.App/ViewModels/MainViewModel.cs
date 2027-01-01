using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Meetings;
using CatToolBox.App.ViewModels.Photos;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.App.ViewModels;

/// <summary>Owns navigation only: which page is showing (the sidebar sets <see cref="CurrentPage"/> directly), plus loading every page once at startup.</summary>
public sealed partial class MainViewModel : ObservableObject, IRecipient<NavigateRequest>
{
    private readonly CategoryCatalog _catalog;
    private readonly MessageSourceCatalog _sourceCatalog;
    private readonly IUiDispatcher _ui;

    public MainViewModel(
        HomeViewModel home, TodoListViewModel todos, CategoriesViewModel categories, MessageSourcesViewModel sources,
        SettingsViewModel settings,
        MatchesViewModel alerts, ApifySettingsViewModel alertSettings, RiserbotPageViewModel riserbot,
        RiserbotSettingsViewModel riserbotSettings, SerialMonitorViewModel serialMonitor, TextConsoleViewModel textConsole, LogViewModel log, CategoryCatalog catalog, MessageSourceCatalog sourceCatalog, IMessenger messenger, IUiDispatcher ui, AboutViewModel about,
        MeetingSettingsViewModel meetingSettings, MeetingPageViewModel meeting,
        PhotosViewModel photos, PhotoSettingsViewModel photoSettings, WeatherViewModel weather)
    {
        Home = home;
        Todos = todos;
        Categories = categories;
        Sources = sources;
        Classification = new ClassificationViewModel(categories, sources);
        TodoPage = new TodoPageViewModel(todos, Classification);
        Settings = settings;
        Photos = photos;
        PhotoSettings = photoSettings;
        SettingsPage = new SettingsPageViewModel(settings, alertSettings, riserbotSettings, meetingSettings, photoSettings, weather);
        Riserbot = riserbot;
        Meeting = meeting;
        Alerts = alerts;
        SerialMonitor = serialMonitor;
        TextConsole = textConsole;
        Log = log;
        About = about;
        StatusBar = new StatusBarViewModel(alerts, todos, categories, sources,
            new Dictionary<AppPage, IPageStatus> { [AppPage.SerialMonitor] = serialMonitor, [AppPage.TextConsole] = textConsole });
        TodoPage.PropertyChanged += (_, _) => UpdateStatusBar();
        _catalog = catalog;
        _sourceCatalog = sourceCatalog;
        _ui = ui;
        messenger.Register(this);
    }

    public HomeViewModel Home { get; }
    public TodoListViewModel Todos { get; }
    public CategoriesViewModel Categories { get; }
    public MessageSourcesViewModel Sources { get; }
    public ClassificationViewModel Classification { get; }
    public TodoPageViewModel TodoPage { get; }
    public SettingsViewModel Settings { get; }
    public PhotosViewModel Photos { get; }
    public PhotoSettingsViewModel PhotoSettings { get; }
    public SettingsPageViewModel SettingsPage { get; }
    public MatchesViewModel Alerts { get; }
    public RiserbotPageViewModel Riserbot { get; }
    public MeetingPageViewModel Meeting { get; }
    public SerialMonitorViewModel SerialMonitor { get; }
    public TextConsoleViewModel TextConsole { get; }
    public LogViewModel Log { get; }
    public AboutViewModel About { get; }
    public StatusBarViewModel StatusBar { get; }

    partial void OnCurrentPageChanged(AppPage value)
    {
        if (value == AppPage.Home)
            Home.RefreshAlerts();   // the alert list can be cleared on its own page, which reports nothing
        if (value == AppPage.Photos)
            _ = Photos.RefreshAsync();   // files may have arrived, settings may have changed
        UpdateStatusBar();
    }

    private void UpdateStatusBar() =>
        StatusBar.SetPage(CurrentPage, TodoPage.SelectedTab == TodoPageViewModel.ClassificationTab);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentViewModel))]
    private AppPage _currentPage = AppPage.Home;

    public object CurrentViewModel => CurrentPage switch
    {
        AppPage.Todos => TodoPage,
        AppPage.Meeting => Meeting,
        AppPage.Photos => Photos,
        AppPage.Settings => SettingsPage,
        AppPage.Apify => Alerts,
        AppPage.Riserbot => Riserbot,
        AppPage.SerialMonitor => SerialMonitor,
        AppPage.TextConsole => TextConsole,
        AppPage.Log => Log,
        AppPage.About => About,
        _ => Home,
    };

    public void Receive(NavigateRequest message) => _ui.Post(() =>
    {
        if (message.Page == AppPage.Todos)
            TodoPage.SelectedTab = TodoPageViewModel.ListTab;
        if (message.SettingsTab is { } tab)
            SettingsPage.SelectedTab = tab;
        CurrentPage = message.Page;
        if (message.TodoId is { } id)
            Todos.Open(id);
    });

    /// <summary>Loads categories and message sources first (every page needs them), then the pages.</summary>
    public async Task InitializeAsync()
    {
        await _catalog.ReloadAsync();
        await _sourceCatalog.ReloadAsync();
        await Todos.ReloadAsync();
        await Home.ReloadAsync();
        Settings.Load();
        PhotoSettings.Load();
        // Not awaited: finishing an interrupted move can take a while and must not hold the window back.
        _ = Photos.InitializeAsync();
    }
}
