using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.ViewModels.Apify;

/// <summary>One matched post as a table row.</summary>
public sealed class MatchRow(ApifyPost post) : ObservableObject
{
    private const int PreviewLength = 120;

    public ApifyPost Post { get; } = post;
    public string PostedAtText => Post.PostedAt?.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "";
    public string OwnerDisplay => ApifyText.Owner(Post.Owner);
    public string? Keyword => Post.MatchedKeyword;
    public string Caption => Post.Caption;
    public string CaptionPreview => NotificationTemplate.Preview(Post.Caption, PreviewLength);

    /// <summary>Re-reads the text that depends on the language.</summary>
    public void Relabel() => OnPropertyChanged(nameof(OwnerDisplay));
}

/// <summary>
/// The matches tab: the list, check now, start / stop the schedule, and the status line.
/// Coordinator and scheduler report changes from any thread; every change is applied on the UI thread.
/// </summary>
public sealed partial class MatchesViewModel : ObservableObject
{
    private readonly IPostStore _store;
    private readonly ApifyCoordinator _coordinator;
    private readonly ApifyScheduler _scheduler;
    private readonly IUrlOpener _urls;
    private readonly ActivityLog _log;

    public MatchesViewModel(
        IPostStore store, ApifyCoordinator coordinator, ApifyScheduler scheduler, IUrlOpener urls, ActivityLog log, IUiDispatcher ui)
    {
        _store = store;
        _coordinator = coordinator;
        _scheduler = scheduler;
        _urls = urls;
        _log = log;

        SyncItems();
        coordinator.Changed += (_, _) => ui.Post(Refresh);
        scheduler.Changed += (_, _) => ui.Post(Refresh);
        Translator.Instance.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(string.Empty);
            foreach (var row in Items)
                row.Relabel();
        };
    }

    public ObservableCollection<MatchRow> Items { get; } = [];

    public string StatusText => _coordinator.Status;

    public string LastCheckText => _coordinator.LastCheck is { } at
        ? Translator.Instance.Get("Apify.Status.LastCheck", Time(at))
        : Translator.Instance.Get("Apify.Status.NeverChecked");

    public string NextCheckText => _scheduler.NextCheckAt is { } at
        ? Translator.Instance.Get("Apify.Status.NextCheck", Time(at))
        : Translator.Instance.Get("Apify.Status.AutoOff");

    public string CountText => Translator.Instance.Get("Apify.Matches.Count", Items.Count);

    public string PollingButtonText =>
        Translator.Instance.Get(_scheduler.IsRunning ? "Apify.Button.StopPolling" : "Apify.Button.StartPolling");

    [RelayCommand]
    private Task CheckNowAsync() => _coordinator.RunAsync();

    [RelayCommand]
    private void TogglePolling()
    {
        if (_scheduler.IsRunning)
        {
            _scheduler.Stop();
            _log.Add(Translator.Instance.Get("Apify.Log.PollingStopped"));
        }
        else if (_scheduler.Start())
        {
            _log.Add(Translator.Instance.Get("Apify.Log.PollingStarted", _scheduler.IntervalMinutes));
        }
    }

    [RelayCommand(CanExecute = nameof(HasItems))]
    private void Clear()
    {
        _store.ClearMatches();
        _store.Save();
        _log.Add(Translator.Instance.Get("Apify.Log.Cleared"));
        Refresh();
    }

    private bool HasItems() => Items.Count > 0;

    [RelayCommand]
    private void Open(MatchRow? row)
    {
        if (row is not null)
            _urls.Open(row.Post.Url);
    }

    private static string Time(DateTimeOffset at) => at.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);

    private void Refresh()
    {
        SyncItems();
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(LastCheckText));
        OnPropertyChanged(nameof(NextCheckText));
        OnPropertyChanged(nameof(PollingButtonText));
    }

    private void SyncItems()
    {
        var matches = _store.Matches;
        if (matches.Select(p => p.Id).SequenceEqual(Items.Select(r => r.Post.Id)))
            return;

        Items.Clear();
        foreach (var post in matches)
            Items.Add(new MatchRow(post));
        OnPropertyChanged(nameof(CountText));
        ClearCommand.NotifyCanExecuteChanged();
    }
}
