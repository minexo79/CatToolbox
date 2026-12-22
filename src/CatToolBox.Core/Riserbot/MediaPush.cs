namespace CatToolBox.Core.Riserbot;

/// <summary>
/// What the PC is playing right now. <see cref="PositionMs"/> is where the track is at the moment it was read (the Pi counts on
/// from there while <see cref="Playing"/>); <see cref="Art"/> is a small JPEG, or null when there is no cover.
/// </summary>
public sealed record MediaNow(string App, string Title, string Artist, string Album, bool Playing, long? DurationMs, long? PositionMs, byte[]? Art)
{
    /// <summary>True when the Pi would show the same thing. The position is left out: it moves all the time and the Pi keeps its own clock.</summary>
    public bool SameShown(MediaNow? other) =>
        other is not null && App == other.App && Title == other.Title && Artist == other.Artist && Album == other.Album
        && Playing == other.Playing && DurationMs == other.DurationMs
        && (ReferenceEquals(Art, other.Art) || (Art is not null && other.Art is not null && Art.AsSpan().SequenceEqual(other.Art)));
}

/// <summary>One push to the Pi. <see cref="Now"/> is null when nothing is playing.</summary>
public sealed record MediaSnapshot(MediaNow? Now);

/// <summary>Reads what the PC is playing (the Windows media session). Implemented by the App; <see cref="Changed"/> may fire on any thread and often.</summary>
public interface IMediaSource
{
    Task<MediaNow?> ReadAsync(CancellationToken ct);
    event EventHandler? Changed;
}

public enum MediaAction { PlayPause, Next, Previous }

/// <summary>Acts on the player the Pi is showing (the Windows current media session).</summary>
public interface IMediaControl
{
    /// <summary>False when there is no player or it refused.</summary>
    Task<bool> ControlAsync(MediaAction action);
}

public interface IMediaFeed
{
    /// <summary>Null until the first read has finished, so "nothing playing" never replaces the Pi's screen by accident.</summary>
    MediaSnapshot? Snapshot();
    event EventHandler? Changed;
}
