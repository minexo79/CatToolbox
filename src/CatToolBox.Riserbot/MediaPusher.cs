using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Sends what is playing to the Pi (see <see cref="FeedPusher"/>): take the current snapshot (none yet: wait) → send
/// <c>media.now</c>, then the cover if this link has not got it yet, frames 100 ms apart.
/// The cover has an id; a pause or a seek repeats the id and does not resend the picture. A new link starts over and sends it again.
/// An older Pi answers <c>bad_type</c>; the client ignores that and keeps the connection.
/// </summary>
public sealed class MediaPusher(AgentClient client, IMediaFeed feed, ILogger<MediaPusher> log, TimeSpan? gap = null)
    : FeedPusher(client, h => feed.Changed += h, h => feed.Changed -= h, log, "the playing track", gap)
{
    private int _nextArtId;
    private long _artConnection = -1;
    private byte[]? _artSent;
    private int _artSentId;

    protected override async Task PushAsync(long connection, CancellationToken ct)
    {
        if (feed.Snapshot() is not { } snapshot)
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
        if (!Client.Send(MediaFrames.Now(snapshot.Now, art is null ? null : _artSentId), connection))
            return;
        if (!sendArt)
            return;
        _artConnection = -1;
        foreach (var frame in MediaFrames.Art(_artSentId, art!))
        {
            await Task.Delay(Gap, ct);
            if (!Client.Send(frame, connection))
                return;
        }
        _artConnection = connection;
        _artSent = art;
    }
}
