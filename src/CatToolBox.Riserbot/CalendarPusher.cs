using System.Threading.Channels;
using CatToolBox.Core.Calendar;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Sends the calendar list to the Pi:
///   Online, or the feed changed → take the current snapshot (none yet: wait) → send its frames, 100 ms apart.
/// One batch at a time: a change during a batch is sent after it. A batch belongs to one connection; if that connection
/// drops, the rest is abandoned and the next Online sends the whole list again from seq 0. The gap between frames is
/// waited on this class's own task, so status reports keep flowing in between.
/// </summary>
public sealed class CalendarPusher : IDisposable
{
    private readonly AgentClient _client;
    private readonly ICalendarFeed _feed;
    private readonly ILogger _log;
    private readonly TimeSpan _gap;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public CalendarPusher(AgentClient client, ICalendarFeed feed, ILogger<CalendarPusher> log, TimeSpan? gap = null)
    {
        _client = client;
        _feed = feed;
        _log = log;
        _gap = gap ?? TimeSpan.FromMilliseconds(100);
        client.StateChanged += OnStateChanged;
        feed.Changed += OnFeedChanged;
        _ = Task.Run(() => RunAsync(_stop.Token));
    }

    public void Dispose()
    {
        _client.StateChanged -= OnStateChanged;
        _feed.Changed -= OnFeedChanged;
        _stop.Cancel();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_client.State == AgentState.Online)
            _wake.Writer.TryWrite(true);
    }

    private void OnFeedChanged(object? sender, EventArgs e) => _wake.Writer.TryWrite(true);

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var _ in _wake.Reader.ReadAllAsync(ct))
            {
                try
                {
                    await PushAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning("RiserBot: the calendar could not be pushed ({Error})", ex.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task PushAsync(CancellationToken ct)
    {
        if (_client.State != AgentState.Online)
            return;
        var connection = _client.Connection;
        if (_feed.Snapshot() is not { } snapshot)
            return;
        foreach (var frame in CalendarFrames.Build(snapshot))
        {
            if (!_client.Send(frame, connection))
                return;
            await Task.Delay(_gap, ct);
        }
    }
}
