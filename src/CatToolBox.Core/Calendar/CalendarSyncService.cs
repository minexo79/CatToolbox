using Microsoft.Extensions.Logging;

namespace CatToolBox.Core.Calendar;

/// <summary>
/// Holds the events of every linked calendar and keeps them fresh:
///   SyncAsync         → fetch each linked source; a source that succeeds replaces its own events, a source that fails
///                       keeps what it had. At least one success saves the cache and raises Changed; none changes nothing,
///                       so being offline never clears the Pi's list.
///   DisconnectAsync   → forget the account, drop its events, save and raise Changed at once.
/// Syncs run one at a time; a second request waits for the first. A fetch that returns after its source was disconnected
/// is discarded. Exception messages are not logged: they can quote event titles or tokens.
/// 單一來源失敗沿用舊資料；全部失敗不更新，避免把 Pi 上的行程清掉。
/// </summary>
public sealed class CalendarSyncService : ICalendarFeed
{
    private readonly IReadOnlyList<ICalendarSource> _sources;
    private readonly ICalendarCache _cache;
    private readonly Func<string> _noTitle;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _generation = [];
    private CalendarCacheData? _data;

    public CalendarSyncService(IEnumerable<ICalendarSource> sources, ICalendarCache cache, Func<string> noTitle,
        TimeProvider clock, ILogger<CalendarSyncService> log)
    {
        _sources = [.. sources];
        _cache = cache;
        _noTitle = noTitle;
        _clock = clock;
        _log = log;
        _data = cache.Load();
    }

    public event EventHandler? Changed;
    /// <summary>Raised after every attempt, successful or not: a source may have found that it needs a new sign-in.</summary>
    public event EventHandler? Attempted;

    public IReadOnlyList<ICalendarSource> Sources => _sources;
    public bool AnyLinked => _sources.Any(s => s.Link != CalendarLink.NotLinked);
    public DateTimeOffset? LastSuccess { get { lock (_gate) return _data?.LastSuccess; } }

    public CalendarSnapshot? Snapshot()
    {
        lock (_gate)
        {
            if (_data is null)
                return null;
            string[] linked = [.. _sources.Where(s => s.Link != CalendarLink.NotLinked).Select(s => s.Id)];
            var (from, to) = CalendarRules.Range(_clock.GetUtcNow(), _clock.LocalTimeZone);
            var events = _data.Events.Where(p => linked.Contains(p.Key)).SelectMany(p => p.Value);
            return new(linked, CalendarRules.Merge(events, from.ToUnixTimeMilliseconds(), to.ToUnixTimeMilliseconds(), _noTitle()));
        }
    }

    public async Task SyncAsync(CancellationToken ct = default)
    {
        await _one.WaitAsync(ct);
        try
        {
            var (from, to) = CalendarRules.Range(_clock.GetUtcNow(), _clock.LocalTimeZone);
            var linked = _sources.Where(s => s.Link != CalendarLink.NotLinked).ToList();
            var results = await Task.WhenAll(linked.Select(s => FetchAsync(s, from, to, ct)));
            lock (_gate)
            {
                var fresh = results.Where(r => r.Events is not null && r.Generation == Generation(r.Id)).ToList();
                if (fresh.Count == 0)
                    return;
                var events = _data is null ? [] : new Dictionary<string, List<CalendarEvent>>(_data.Events);
                foreach (var r in fresh)
                    events[r.Id] = [.. r.Events!];
                _data = new(_clock.GetUtcNow(), events);
                _cache.Save(_data);
            }
        }
        finally
        {
            _one.Release();
            Attempted?.Invoke(this, EventArgs.Empty);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task DisconnectAsync(string id)
    {
        var source = _sources.First(s => s.Id == id);
        lock (_gate)
            _generation[id] = Generation(id) + 1;
        await source.DisconnectAsync();
        lock (_gate)
        {
            var events = _data is null ? [] : new Dictionary<string, List<CalendarEvent>>(_data.Events);
            events.Remove(id);
            _data = new(_data?.LastSuccess, events);
            _cache.Save(_data);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private int Generation(string id) => _generation.GetValueOrDefault(id);

    private async Task<(string Id, int Generation, IReadOnlyList<CalendarEvent>? Events)> FetchAsync(
        ICalendarSource source, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        int generation;
        lock (_gate)
            generation = Generation(source.Id);
        try
        {
            var events = await source.FetchAsync(from, to, ct);
            _log.LogInformation("Calendar: {Source} returned {Count} events", source.Id, events.Count);
            return (source.Id, generation, events);
        }
        catch (CalendarLoginRequiredException)
        {
            _log.LogWarning("Calendar: {Source} needs a new sign-in", source.Id);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _log.LogWarning("Calendar: {Source} could not be read ({Error}); its previous events are kept", source.Id, ex.GetType().Name);
        }
        return (source.Id, generation, null);
    }
}
