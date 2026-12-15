using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// The home page: how many todos are open, the first few of them, how many post alerts were caught, and a cat whose face
/// follows the open count (<see cref="CatMoodRule"/>). Reloads when a todo changes or a check finishes.
/// </summary>
public sealed partial class HomeViewModel : ObservableObject, IRecipient<TodoChanged>
{
    public const int PreviewCount = 5;

    private readonly TodoService _todos;
    private readonly IPostStore _posts;
    private readonly IUiDispatcher _ui;
    private int _version;
    private Task _pending = Task.CompletedTask;

    public HomeViewModel(TodoService todos, IPostStore posts, ApifyCoordinator coordinator, IMessenger messenger, IUiDispatcher ui)
    {
        _todos = todos;
        _posts = posts;
        _ui = ui;
        messenger.Register(this);
        coordinator.Changed += (_, _) => ui.Post(RefreshAlerts);
        Translator.Instance.LanguageChanged += (_, _) => OnPropertyChanged(nameof(MoodText));
    }

    public ObservableCollection<TodoItem> Preview { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mood), nameof(MoodText), nameof(HasOpenTodos))]
    private int _openCount;

    [ObservableProperty]
    private int _alertCount;

    public bool HasOpenTodos => OpenCount > 0;
    public CatMood Mood => CatMoodRule.FromOpenTodos(OpenCount);
    public string MoodText => Translator.Instance.Get($"Home.Mood.{Mood}");

    /// <summary>Completes when the latest reload has finished (used by tests).</summary>
    public Task WhenIdle => _pending;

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

    private void RefreshAlerts() => AlertCount = _posts.Matches.Count;
}
