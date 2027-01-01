using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// The home page: how many todos are open, the first few of them, the newest post alerts, and a cat whose face
/// follows the open count (<see cref="CatMoodRule"/>). Reloads when a todo changes or a check finishes.
/// </summary>
public sealed partial class HomeViewModel : ObservableObject, IRecipient<TodoChanged>
{
    public const int PreviewCount = 5;

    private readonly TodoService _todos;
    private readonly IPostStore _posts;
    private readonly IUrlOpener _urls;
    private readonly IUiDispatcher _ui;
    private readonly ISettingsService _settings;
    private readonly IMessenger _messenger;
    private int _version;
    private Task _pending = Task.CompletedTask;

    public HomeViewModel(
        TodoService todos, IPostStore posts, ApifyCoordinator coordinator, IUrlOpener urls, ISettingsService settings, RiserbotViewModel riserbot, IMessenger messenger, IUiDispatcher ui,
        WeatherCardViewModel weather)
    {
        Weather = weather;
        Riserbot = riserbot;
        _todos = todos;
        _posts = posts;
        _urls = urls;
        _ui = ui;
        _settings = settings;
        _messenger = messenger;
        messenger.Register(this);
        coordinator.Changed += (_, _) => ui.Post(RefreshAlerts);
        settings.Changed += (_, _) => ui.Post(() => OnPropertyChanged(nameof(CatImage)));
        Translator.Instance.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MoodText));
            foreach (var row in Alerts)
                row.Relabel();
        };
    }

    public WeatherCardViewModel Weather { get; }

    /// <summary>The connection state shown on the last card.</summary>
    public RiserbotViewModel Riserbot { get; }

    public ObservableCollection<TodoItem> Preview { get; } = [];

    /// <summary>The newest caught posts, shown beside the todos.</summary>
    public ObservableCollection<MatchRow> Alerts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mood), nameof(MoodText), nameof(CatImage), nameof(HasOpenTodos))]
    private int _openCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAlerts))]
    private int _alertCount;

    public bool HasOpenTodos => OpenCount > 0;
    public bool HasAlerts => AlertCount > 0;
    public CatMood Mood => CatMoodRule.FromOpenTodos(OpenCount);
    /// <summary>Pack URI of the picture for the chosen breed (Settings) and the current mood.</summary>
    public string CatImage => $"/Assets/Cat/{_settings.Current.CatBreed.ToString().ToLowerInvariant()}-{Mood.ToString().ToLowerInvariant()}.png";
    public string MoodText => Translator.Instance.Get($"Home.Mood.{Mood}");

    /// <summary>Completes when the latest reload has finished (used by tests).</summary>
    public Task WhenIdle => _pending;

    /// <summary>The quick-launch cards: ask the main window to show a page. This view model knows no page itself.</summary>
    [RelayCommand]
    private void OpenPage(AppPage page) => _messenger.Send(new NavigateRequest(page));

    /// <summary>An "Up next" row: show the todo page with that todo's details open.</summary>
    [RelayCommand]
    private void OpenTodo(TodoItem item) => _messenger.Send(new NavigateRequest(AppPage.Todos, item.Id));

    /// <summary>An alert row: open the post; without an address, show the alerts page.</summary>
    [RelayCommand]
    private void OpenAlert(MatchRow row)
    {
        if (string.IsNullOrWhiteSpace(row.Post.Url))
            _messenger.Send(new NavigateRequest(AppPage.Apify));
        else
            _urls.Open(row.Post.Url);
    }

    public void Receive(TodoChanged message) => _ui.Post(() => _pending = ReloadAsync());

    public async Task ReloadAsync()
    {
        RefreshAlerts();
        var version = ++_version;
        var open = await _todos.ListAsync(new TodoFilter(View: Core.Enums.TodoView.Open));
        if (version != _version)
            return;   // a newer reload is on its way

        OpenCount = open.Count;
        Preview.Clear();
        foreach (var item in open.Take(PreviewCount))
            Preview.Add(item);
    }

    public void RefreshAlerts()
    {
        var matches = _posts.Matches;
        AlertCount = matches.Count;
        var newest = matches.Take(PreviewCount).ToList();
        if (newest.Select(p => p.Id).SequenceEqual(Alerts.Select(r => r.Post.Id)))
            return;

        Alerts.Clear();
        foreach (var post in newest)
            Alerts.Add(new MatchRow(post));
    }
}
