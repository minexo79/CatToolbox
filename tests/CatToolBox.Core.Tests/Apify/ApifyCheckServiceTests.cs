using System.Net;
using System.Text.Json;
using CatToolBox.Core.Apify;
using Microsoft.Extensions.Time.Testing;

namespace CatToolBox.Core.Tests.Apify;

public sealed class ApifyCheckServiceTests
{
    private readonly FakeClient _client = new();
    private readonly FakeSettings _settings = new();
    private readonly FakeStore _store = new();
    private readonly ApifyCheckService _sut;

    public ApifyCheckServiceTests() => _sut = new ApifyCheckService(_client, _settings, _store, new FakeTimeProvider());

    private static string Item(string id, string day, string caption = "photographer wanted") =>
        $$"""{"id":"{{id}}","caption":"{{caption}}","timestamp":"2026-01-{{day}}T00:00:00Z"}""";

    private Task<CheckResult> Check() => _sut.CheckAsync(CancellationToken.None);

    [Fact]
    public async Task Apify_first_check_is_flagged_and_records_everything()
    {
        _client.Datasets["d1"] = [Item("a", "01"), Item("b", "02", "nothing")];

        var result = await Check();

        Assert.Equal(CheckOutcome.Done, result.Outcome);
        Assert.True(result.IsFirstSync);
        Assert.Equal((1, 2, 2), (result.Runs, result.Total, result.Fresh));
        Assert.Equal("photographer", Assert.Single(result.NewMatches).MatchedKeyword);
        Assert.False(_store.MarkSeen("b"));
        Assert.Equal(1, _store.Saves);
    }

    [Fact]
    public async Task Apify_second_check_of_the_same_data_finds_nothing_new()
    {
        _client.Datasets["d1"] = [Item("a", "01")];
        await Check();

        var result = await Check();

        Assert.False(result.IsFirstSync);
        Assert.Empty(result.NewMatches);
        Assert.Single(_store.Matches);
    }

    [Fact]
    public async Task Apify_newest_post_ends_up_on_top()
    {
        _client.Datasets["d1"] = [Item("new", "09"), Item("old", "01")];

        await Check();

        Assert.Equal(["new", "old"], _store.Matches.Select(p => p.Id));
    }

    [Fact]
    public async Task Apify_no_runs()
    {
        var result = await Check();

        Assert.Equal(CheckOutcome.NoRuns, result.Outcome);
    }

    [Theory]
    [InlineData("", "id", "k", MissingField.Token)]
    [InlineData("t", " ", "k", MissingField.SourceId)]
    [InlineData("t", "id", " ", MissingField.Keyword)]
    public async Task Apify_missing_field_stops_before_any_request(string token, string sourceId, string keyword, MissingField missing)
    {
        _settings.Token = token;
        _settings.Current = new ApifySettings { SourceId = sourceId, Keywords = [keyword] };

        var result = await Check();

        Assert.Equal(CheckOutcome.Incomplete, result.Outcome);
        Assert.Equal(missing, result.Missing);
        Assert.Equal(0, _client.Calls);
    }

    [Fact]
    public async Task Apify_a_check_already_running_is_reported_as_busy()
    {
        _client.Gate = new TaskCompletionSource();
        var first = Check();

        var second = await Check();

        Assert.Equal(CheckOutcome.Busy, second.Outcome);
        _client.Gate.SetResult();
        await first;
        Assert.Equal(CheckOutcome.NoRuns, (await Check()).Outcome);
    }

    [Fact]
    public async Task Apify_failure_on_second_dataset_marks_nothing_seen()
    {
        _client.Datasets["d1"] = [Item("a", "01")];
        _client.Datasets["d2"] = [];
        _client.Failures["d2"] = new HttpRequestException("down");

        var result = await Check();

        Assert.Equal(CheckOutcome.NetworkError, result.Outcome);
        Assert.True(_store.IsEmpty);
        Assert.Empty(_store.Matches);
    }

    public static TheoryData<Exception, CheckOutcome> Errors => new()
    {
        { new ApifyException(HttpStatusCode.Unauthorized, "bad"), CheckOutcome.ApiError },
        { new TaskCanceledException(), CheckOutcome.Timeout },
        { new JsonException("broken"), CheckOutcome.Failed },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public async Task Apify_errors_become_outcomes(Exception error, CheckOutcome expected)
    {
        _client.Datasets["d1"] = [];
        _client.Failures["d1"] = error;

        var result = await Check();

        Assert.Equal(expected, result.Outcome);
        Assert.Same(error, result.Error);
    }

    [Fact]
    public async Task Apify_cancellation_is_not_swallowed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _sut.CheckAsync(cts.Token));
    }

    private sealed class FakeClient : IApifyClient
    {
        public Dictionary<string, string[]> Datasets { get; } = [];
        public Dictionary<string, Exception> Failures { get; } = [];
        public TaskCompletionSource? Gate { get; set; }
        public int Calls { get; private set; }

        public async Task<IReadOnlyList<string>> GetDatasetIdsAsync(string token, ApifySourceKind kind, string sourceId, int limit, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls++;
            if (Gate is not null)
                await Gate.Task;
            return Datasets.Keys.ToList();
        }

        public Task<IReadOnlyList<JsonElement>> GetItemsAsync(string token, string datasetId, CancellationToken ct)
        {
            if (Failures.TryGetValue(datasetId, out var error))
                throw error;
            IReadOnlyList<JsonElement> items = Datasets[datasetId].Select(j => JsonDocument.Parse(j).RootElement.Clone()).ToList();
            return Task.FromResult(items);
        }
    }

    private sealed class FakeSettings : IApifySettingsStore
    {
        public ApifySettings Current { get; set; } = new() { SourceId = "task", Keywords = ["photographer"] };
        public string Token { get; set; } = "token";
        public void Update(ApifySettings settings) => Current = settings;
        public void SetToken(string token) => Token = token;
        public event EventHandler? Changed { add { } remove { } }
    }

    private sealed class FakeStore : IPostStore
    {
        private readonly HashSet<string> _seen = [];
        private readonly List<ApifyPost> _matches = [];
        public int Saves { get; private set; }
        public bool IsEmpty => _seen.Count == 0;
        public IReadOnlyList<ApifyPost> Matches => _matches;
        public bool MarkSeen(string id) => _seen.Add(id);
        public void AddMatch(ApifyPost post) => _matches.Insert(0, post);
        public void ClearMatches() => _matches.Clear();
        public void ClearSeen() => _seen.Clear();
        public void Save() => Saves++;
    }
}
