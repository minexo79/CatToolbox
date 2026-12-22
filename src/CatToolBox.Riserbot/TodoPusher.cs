using System.Threading.Channels;
using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Sends the open todos to the Pi, the same way <see cref="CalendarPusher"/> sends the calendar:
///   Online, or the list changed → take the current snapshot (none yet: wait) → send its frames, 100 ms apart.
/// A batch belongs to one connection; if that drops, the rest is abandoned and the next Online sends the whole list from seq 0.
/// An older Pi answers <c>bad_type</c> to <c>todo.list</c>; the client ignores that and keeps the connection.
/// </summary>
public sealed class TodoPusher : IDisposable
{
    private readonly AgentClient _client;
    private readonly ITodoFeed _feed;
    private readonly ILogger _log;
    private readonly TimeSpan _gap;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public TodoPusher(AgentClient client, ITodoFeed feed, ILogger<TodoPusher> log, TimeSpan? gap = null)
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
                    _log.LogWarning("RiserBot: the todo list could not be pushed ({Error})", ex.GetType().Name);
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
        foreach (var frame in TodoFrames.Build(snapshot))
        {
            if (!_client.Send(frame, connection))
                return;
            await Task.Delay(_gap, ct);
        }
    }
}
