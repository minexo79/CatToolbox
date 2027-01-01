using System.Text.Json;
using CatToolBox.App.Apify;
using CatToolBox.App.Logging;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.Core.Apify;
using CatToolBox.Infrastructure.Apify;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CatToolBox.App.Tests.Apify;

/// <summary>The real Apify services over a temp folder; only the network, the toast, the browser and the clock are fakes.</summary>
internal sealed class ApifyHarness : IDisposable
{
    public sealed class FakeClient : IApifyClient
    {
        public List<string> Items { get; } = [];
        public Exception? Failure { get; set; }
        public TaskCompletionSource? Gate { get; set; }
        public int Calls { get; private set; }

        public async Task<IReadOnlyList<string>> GetDatasetIdsAsync(string token, ApifySourceKind kind, string sourceId, int limit, CancellationToken ct)
        {
            Calls++;
            if (Gate is not null)
                await Gate.Task;
            if (Failure is not null)
                throw Failure;
            return ["d1"];
        }

        public Task<IReadOnlyList<JsonElement>> GetItemsAsync(string token, string datasetId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<JsonElement>>(Items.Select(j => JsonDocument.Parse(j).RootElement.Clone()).ToList());
    }

    public sealed class FakeToast : IToastService
    {
        public List<(string Title, string Message, Action Click)> Shown { get; } = [];
        public List<string?> Images { get; } = [];
        public void Show(string title, string message, Action onClick, string? imageUrl = null)
        {
            Shown.Add((title, message, onClick));
            Images.Add(imageUrl);
        }
    }

    public sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format) =>
            Lines.Add(format(state, error) + error);
    }

    private readonly TempRoot _root = new();
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.Zero));
    public FakeClient Client { get; } = new();
    public FakeToast Toast { get; } = new();
    public List<string?> Opened { get; } = [];
    public int PageShown { get; private set; }
    public CapturingLogger<ActivityLog> Logger { get; } = new();
    public ApifySettingsStore Settings { get; }
    public PostStore Store { get; }
    public ActivityLog Log { get; }
    public ApifyNotifier Notifier { get; }
    public ApifyCoordinator Coordinator { get; }
    public ApifyScheduler Scheduler { get; }
    public CatToolBox.Infrastructure.AppPaths Paths => _root.Paths;

    private sealed class RecordingOpener(List<string?> opened) : IUrlOpener
    {
        public void Open(string? url) => opened.Add(url);
    }

    public ApifyHarness(bool complete = true)
    {
        Settings = new ApifySettingsStore(
            new JsonSettingsService(_root.Paths, Clock, NullLogger<JsonSettingsService>.Instance),
            new CatToolBox.Infrastructure.Calendar.DpapiSecretStore(_root.Paths, NullLogger<CatToolBox.Infrastructure.Calendar.DpapiSecretStore>.Instance));
        Store = new PostStore(_root.Paths, Clock, NullLogger<PostStore>.Instance);
        if (complete)
        {
            Settings.SetToken("secret-token");
            Settings.Update(Settings.Current with { SourceId = "task", Keywords = ["photo"] });
        }
        Log = new ActivityLog(Logger);
        Notifier = new ApifyNotifier(Toast, new RecordingOpener(Opened), Settings, () => PageShown++);
        Coordinator = new ApifyCoordinator(new ApifyCheckService(Client, Settings, Store, Clock), Settings, Notifier, Log, Clock);
        Scheduler = new ApifyScheduler(Coordinator, Settings, Clock);
        Riserbot = new RiserbotHarness(_root.Paths);
    }

    public RiserbotHarness Riserbot { get; }

    public MatchesViewModel CreateMatches() =>
        new(Store, Coordinator, Scheduler, new RecordingOpener(Opened), Log, new ImmediateDispatcher());

    public ApifySettingsViewModel CreateAlertSettings() =>
        new(Settings, Store, Notifier, Log, new CatToolBox.App.Apify.FolderOpener(), Paths);

    public HomeViewModel CreateHome(
        CatToolBox.Core.Services.TodoService todos, CommunityToolkit.Mvvm.Messaging.IMessenger messenger,
        CatToolBox.Core.Abstractions.ISettingsService? settings = null)
    {
        settings ??= new JsonSettingsService(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
        var weather = new WeatherCardViewModel(new CatToolBox.Riserbot.ForecastClient(new System.Net.Http.HttpClient()), settings,
            TimeProvider.System, new ImmediateDispatcher(), messenger);
        return new(todos, Store, Coordinator, new RecordingOpener(Opened), settings,
            Riserbot.CreateStatus(messenger), messenger, new ImmediateDispatcher(), weather);
    }

    public LogViewModel CreateLogPage() =>
        new(new LogFeed(), new ImmediateDispatcher(), new CatToolBox.App.Apify.FolderOpener(), Paths, Riserbot.CreateTraffic());

    public void AddPost(string id, string owner = "club", string caption = "photo wanted SECRETCAPTION") =>
        Client.Items.Add($$"""{"id":"{{id}}","ownerUsername":"{{owner}}","caption":"{{caption}}","url":"https://example.com/{{id}}"}""");

    public void Dispose()
    {
        Scheduler.Dispose();
        _root.Dispose();
    }
}
