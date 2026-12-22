using System.Threading.Channels;
using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Sends what is playing to the Pi, the way <see cref="TodoPusher"/> sends the todos:
///   Online, or the track changed → take the current snapshot (none yet: wait) → send <c>media.now</c>, then the cover if this link
///   has not got it yet, frames 100 ms apart.
/// The cover has an id; a pause or a seek repeats the id and does not resend the picture. A new link starts over and sends it again.
/// An older Pi answers <c>bad_type</c>; the client ignores that and keeps the connection.
/// </summary>
public sealed class MediaPusher : IDisposable
{
    private readonly AgentClient _client;
    private readonly IMediaFeed _feed;
    private readonly ILogger _log;
    private readonly TimeSpan _gap;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private int _nextArtId;
    private long _artConnection = -1;
    private byte[]? _artSent;
    private int _artSentId;

    public MediaPusher(AgentClient client, IMediaFeed feed, ILogger<MediaPusher> log, TimeSpan? gap = null)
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
                    _log.LogWarning("RiserBot: the playing track could not be pushed ({Error})", ex.GetType().Name);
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

        var art = MediaFrames.UsableArt(snapshot.Now);
        var sendArt = false;
        if (art is null)
        {
            _artSent = null;
        }
        else if (_artConnection != connection || !ReferenceEquals(_artSent, art))
        {
            _artSentId = ++_nextArtId;
            sendArt = true;
        }
        // Remember the cover as sent only once its frames went out: a dropped link must send it again.
        if (!_client.Send(MediaFrames.Now(snapshot.Now, art is null ? null : _artSentId), connection))
            return;
        if (!sendArt)
            return;
        _artConnection = -1;
        foreach (var frame in MediaFrames.Art(_artSentId, art!))
        {
            await Task.Delay(_gap, ct);
            if (!_client.Send(frame, connection))
                return;
        }
        _artConnection = connection;
        _artSent = art;
    }
}
