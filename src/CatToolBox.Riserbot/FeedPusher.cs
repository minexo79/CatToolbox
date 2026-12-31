using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// What the calendar, todo and media pushers share:
///   Online, or the feed changed → wake → <see cref="PushAsync"/> on this class's own task.
/// One batch at a time: a change during a batch is sent after it. A batch belongs to one connection; if that connection
/// drops, the rest is abandoned and the next Online starts again. The gap between frames is waited on this task, so
/// status reports keep flowing in between.
/// </summary>
public abstract class FeedPusher : IDisposable
{
    private readonly ILogger _log;
    private readonly string _what;
    private readonly Action _unsubscribeFeed;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <param name="what">Names the feed in the log line of a failed push.</param>
    protected FeedPusher(AgentClient client, Action<EventHandler> subscribeFeed, Action<EventHandler> unsubscribeFeed,
        ILogger log, string what, TimeSpan? gap)
    {
        Client = client;
        _log = log;
        _what = what;
        Gap = gap ?? TimeSpan.FromMilliseconds(100);
        client.StateChanged += OnStateChanged;
        subscribeFeed(OnFeedChanged);
        _unsubscribeFeed = () => unsubscribeFeed(OnFeedChanged);
        _ = Task.Run(() => RunAsync(_stop.Token));
    }

    protected AgentClient Client { get; }

    protected TimeSpan Gap { get; }

    /// <summary>Sends the feed's current state over <paramref name="connection"/>; nothing to send yet → return.</summary>
    protected abstract Task PushAsync(long connection, CancellationToken ct);

    /// <summary>Sends the frames in order, a gap after each; stops when the connection is gone.</summary>
    protected async Task SendAllAsync(IEnumerable<JsonObject> frames, long connection, CancellationToken ct)
    {
        foreach (var frame in frames)
        {
            if (!Client.Send(frame, connection))
                return;
            await Task.Delay(Gap, ct);
        }
    }

    public void Dispose()
    {
        Client.StateChanged -= OnStateChanged;
        _unsubscribeFeed();
        _stop.Cancel();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (Client.State == AgentState.Online)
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
                    if (Client.State == AgentState.Online)
                        await PushAsync(Client.Connection, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning("RiserBot: {What} could not be pushed ({Error})", _what, ex.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) { }
    }
}
