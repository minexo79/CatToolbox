using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// What is playing, for the Pi. Reads once at <see cref="Start"/> and again, a moment after the last notice, whenever the source
/// reports a change (players fire several in a row on a track change). Only a change the Pi would show is passed on: a moving
/// position alone is not one. A cover that did not change keeps the same array, so the pusher can tell.
/// </summary>
public sealed class MediaFeed : IMediaFeed, IDisposable
{
    private readonly IMediaSource _source;
    private readonly ILogger _log;
    private readonly TimeSpan _delay;
    private readonly object _gate = new();
    private MediaSnapshot? _snapshot;
    private CancellationTokenSource? _pending;
    private bool _disposed;

    public MediaFeed(IMediaSource source, ILogger<MediaFeed> log, TimeSpan? delay = null)
    {
        _source = source;
        _log = log;
        _delay = delay ?? TimeSpan.FromMilliseconds(500);
        source.Changed += OnSourceChanged;
    }

    public event EventHandler? Changed;

    public MediaSnapshot? Snapshot() { lock (_gate) return _snapshot; }

    public void Start() => Schedule(TimeSpan.Zero);

    public void Dispose()
    {
        _source.Changed -= OnSourceChanged;
        lock (_gate)
        {
            _disposed = true;
            _pending?.Cancel();
        }
    }

    private void OnSourceChanged(object? sender, EventArgs e) => Schedule(_delay);

    private void Schedule(TimeSpan delay)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_disposed)
                return;
            _pending?.Cancel();
            cts = _pending = new CancellationTokenSource();
        }
        _ = Task.Run(() => LoadAsync(delay, cts.Token));
    }

    private async Task LoadAsync(TimeSpan delay, CancellationToken ct)
    {
        try
        {
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, ct);
            var now = await _source.ReadAsync(ct);
            ct.ThrowIfCancellationRequested();
            lock (_gate)
            {
                var old = _snapshot?.Now;
                if (_snapshot is not null && (now is null ? old is null : now.SameShown(old)))
                    return;   // nothing the Pi shows has changed (e.g. only the position moved)
                if (now is not null && old?.Art is { } oldArt && now.Art is { } art && oldArt.AsSpan().SequenceEqual(art))
                    now = now with { Art = oldArt };   // same cover: keep the same array
                _snapshot = new MediaSnapshot(now);
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _log.LogWarning("RiserBot: the media session could not be read ({Error})", ex.GetType().Name);
        }
    }
}
