using CatToolBox.Core.Calendar;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Core.Tests.Calendar;

public sealed class CalendarRulesTests
{
    private static readonly TimeZoneInfo Taipei = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(8), "t", "t");

    [Fact]
    public void The_range_is_seven_days_from_local_midnight()
    {
        var now = new DateTimeOffset(2026, 12, 16, 20, 30, 0, TimeSpan.Zero);   // 17th 04:30 in Taipei
        var (from, to) = CalendarRules.Range(now, Taipei);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.FromHours(8)), from);
        Assert.Equal(new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.FromHours(8)), to);
    }

    [Fact]
    public void An_all_day_event_runs_from_local_midnight_to_the_exclusive_end_date()
    {
        var e = CalendarRules.AllDay("假", new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 19), "google", Taipei);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds(), e.StartMs);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 0, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds(), e.EndMs);
        Assert.True(e.AllDay);
    }

    [Theory]
    [InlineData(null, "(No title)")]
    [InlineData("", "(No title)")]
    [InlineData(" \n ", "(No title)")]
    [InlineData("週會", "週會")]
    [InlineData("a\nb", "a b")]
    public void Titles_are_cleaned(string? raw, string expected) => Assert.Equal(expected, CalendarRules.Title(raw, "(No title)"));

    [Fact]
    public void A_long_title_is_cut_at_80_code_units() => Assert.Equal(new string('長', 80), CalendarRules.Title(new string('長', 120), "-"));

    [Fact]
    public void A_surrogate_pair_is_not_split() => Assert.Equal(new string('a', 79), CalendarRules.Title(new string('a', 79) + "🎮tail", "-"));

    private static CalendarEvent At(long start, string source = "google") => new("e" + start, start, start + 10, source, false);

    [Fact]
    public void Merge_sorts_across_sources()
    {
        var merged = CalendarRules.Merge([At(3), At(1, "outlook"), At(2)], 0, 1000, "-");
        Assert.Equal([1L, 2, 3], merged.Select(e => e.StartMs));
    }

    [Fact]
    public void Merge_keeps_the_earliest_100()
    {
        var merged = CalendarRules.Merge(Enumerable.Range(1, 101).Reverse().Select(i => At(i)), 0, 1000, "-");
        Assert.Equal(100, merged.Count);
        Assert.Equal(100, merged[^1].StartMs);
    }

    [Fact]
    public void Merge_drops_events_outside_the_range_and_keeps_running_ones()
    {
        var merged = CalendarRules.Merge([At(50), new("running", 90, 150, "google", false), At(200), At(300)], 100, 300, "-");
        Assert.Equal([90L, 200], merged.Select(e => e.StartMs));
    }

    [Fact]
    public void Merge_keeps_a_zero_length_event_at_the_very_start() =>
        Assert.Single(CalendarRules.Merge([new CalendarEvent("x", 100, 100, "google", false)], 100, 300, "-"));

    [Fact]
    public void Merge_never_lets_the_end_precede_the_start() =>
        Assert.Equal(200, CalendarRules.Merge([new CalendarEvent("x", 200, 150, "google", false)], 100, 300, "-")[0].EndMs);
}

public sealed class CalendarSyncServiceTests
{
    private sealed class FakeSource(string id) : ICalendarSource
    {
        public string Id => id;
        public CalendarLink Link { get; set; } = CalendarLink.Linked;
        public string Account => "me@example.com";
        public List<CalendarEvent> Events { get; } = [];
        public Exception? Fail { get; set; }
        public TaskCompletionSource? Block { get; set; }
        public int Fetches;
        public Task ConnectAsync(CancellationToken ct) { Link = CalendarLink.Linked; return Task.CompletedTask; }
        public Task DisconnectAsync() { Link = CalendarLink.NotLinked; return Task.CompletedTask; }
        public async Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            Fetches++;
            IReadOnlyList<CalendarEvent> result = [.. Events];
            if (Block is { } b)
                await b.Task;
            return Fail is null ? result : throw Fail;
        }
    }

    private sealed class MemoryCache : ICalendarCache
    {
        public CalendarCacheData? Data;
        public CalendarCacheData? Load() => Data;
        public void Save(CalendarCacheData data) => Data = data;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 16, 2, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Log : ILogger<CalendarSyncService>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log_<TState>() { }
        void ILogger.Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format) =>
            Lines.Add(format(state, ex) + ex);
    }

    private readonly FakeSource _google = new("google");
    private readonly FakeSource _outlook = new("outlook");
    private readonly MemoryCache _cache = new();
    private readonly Clock _clock = new();
    private readonly Log _log = new();

    private CalendarSyncService Create() => new([_google, _outlook], _cache, () => "-", _clock, _log);

    private CalendarEvent Event(string title, string source)
    {
        var start = _clock.Now.ToUnixTimeMilliseconds() + 60_000;
        return new(title, start, start + 60_000, source, false);
    }

    [Fact]
    public void There_is_nothing_to_push_before_the_first_fetch() => Assert.Null(Create().Snapshot());

    [Fact]
    public async Task A_sync_publishes_both_sources_and_caches_them()
    {
        _google.Events.Add(Event("g", "google"));
        _outlook.Events.Add(Event("o", "outlook"));
        var sut = Create();
        var raised = 0;
        sut.Changed += (_, _) => raised++;
        await sut.SyncAsync();
        var s = sut.Snapshot()!;
        Assert.Equal(["google", "outlook"], s.Sources);
        Assert.Equal(2, s.Events.Count);
        Assert.Equal(1, raised);
        Assert.Equal(_clock.Now, sut.LastSuccess);
        Assert.Equal(2, Create().Snapshot()!.Events.Count);   // a new instance starts from the cache
    }

    [Fact]
    public async Task One_source_failing_keeps_its_old_events()
    {
        _google.Events.Add(Event("old g", "google"));
        var sut = Create();
        await sut.SyncAsync();
        _google.Fail = new HttpRequestException("offline");
        _outlook.Events.Add(Event("new o", "outlook"));
        await sut.SyncAsync();
        Assert.Equal(["old g", "new o"], sut.Snapshot()!.Events.Select(e => e.Title).Order(StringComparer.Ordinal).Reverse());
    }

    [Fact]
    public async Task Every_source_failing_with_no_cache_leaves_nothing_to_push()
    {
        _google.Fail = _outlook.Fail = new HttpRequestException("offline");
        var sut = Create();
        var raised = 0;
        sut.Changed += (_, _) => raised++;
        await sut.SyncAsync();
        Assert.Null(sut.Snapshot());
        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task A_source_that_is_not_linked_is_not_fetched()
    {
        _outlook.Link = CalendarLink.NotLinked;
        var sut = Create();
        await sut.SyncAsync();
        Assert.Equal(0, _outlook.Fetches);
        Assert.Equal(["google"], sut.Snapshot()!.Sources);
    }

    [Fact]
    public async Task A_source_needing_login_stays_in_sources_with_its_old_events()
    {
        _google.Events.Add(Event("g", "google"));
        var sut = Create();
        await sut.SyncAsync();
        _google.Link = CalendarLink.NeedsLogin;
        _google.Fail = new CalendarLoginRequiredException();
        await sut.SyncAsync();
        Assert.Contains("google", sut.Snapshot()!.Sources);
        Assert.Single(sut.Snapshot()!.Events);
    }

    [Fact]
    public async Task Disconnecting_removes_that_source_at_once()
    {
        _google.Events.Add(Event("g", "google"));
        _outlook.Events.Add(Event("o", "outlook"));
        var sut = Create();
        await sut.SyncAsync();
        var raised = 0;
        sut.Changed += (_, _) => raised++;
        await sut.DisconnectAsync("google");
        var s = sut.Snapshot()!;
        Assert.Equal(["outlook"], s.Sources);
        Assert.Equal(["o"], s.Events.Select(e => e.Title));
        Assert.Equal(1, raised);
        Assert.False(_cache.Data!.Events.ContainsKey("google"));
    }

    [Fact]
    public async Task Disconnecting_everything_leaves_an_empty_list_to_push()
    {
        var sut = Create();
        await sut.DisconnectAsync("google");
        await sut.DisconnectAsync("outlook");
        Assert.Empty(sut.Snapshot()!.Sources);
        Assert.Empty(sut.Snapshot()!.Events);
    }

    [Fact]
    public async Task A_fetch_that_finishes_after_its_source_was_disconnected_is_discarded()
    {
        _google.Events.Add(Event("g", "google"));
        _google.Block = new TaskCompletionSource();
        var sut = Create();
        var sync = sut.SyncAsync();
        await sut.DisconnectAsync("google");
        _google.Block.SetResult();
        await sync;
        Assert.DoesNotContain(sut.Snapshot()!.Events, e => e.Source == "google");
    }

    [Fact]
    public async Task A_sync_requested_during_a_sync_runs_after_it()
    {
        _google.Block = new TaskCompletionSource();
        var sut = Create();
        var first = sut.SyncAsync();
        var second = sut.SyncAsync();
        Assert.Equal(1, _google.Fetches);
        _google.Block.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(2, _google.Fetches);
    }

    [Fact]
    public async Task A_failure_is_logged_without_the_exception_text()
    {
        _google.Fail = new InvalidOperationException("secret-token and 看牙醫");
        await Create().SyncAsync();
        Assert.NotEmpty(_log.Lines);
        Assert.DoesNotContain(_log.Lines, l => l.Contains("secret-token") || l.Contains("看牙醫"));
    }
}
