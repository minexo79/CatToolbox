using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot;

/// <summary>
/// The <c>media.now</c> message (what is playing, one frame) and the <c>media.art</c> messages (the cover, a JPEG as base64 in
/// pieces) that go with it. Every message is at most 4096 bytes.
/// </summary>
public static class MediaFrames
{
    public const int MaxApp = 40;
    public const int MaxTitle = 100;
    public const int MaxArtist = 80;
    public const int MaxAlbum = 80;

    /// <summary>The largest cover sent (JPEG bytes); a bigger one is dropped and the Pi shows no picture.</summary>
    public const int MaxArtBytes = 16 * 1024;

    /// <summary>Raw bytes per <c>media.art</c> frame: 2700 become 3600 base64 characters, plus the few dozen of the envelope.</summary>
    public const int ArtChunkBytes = 2700;

    /// <summary>Null <paramref name="now"/> = nothing is playing. <paramref name="artId"/> names the cover the Pi will get in <c>media.art</c> frames.</summary>
    public static JsonObject Now(MediaNow? now, int? artId)
    {
        var o = new JsonObject { ["type"] = "media.now", ["active"] = now is not null };
        if (now is null)
            return o;
        var app = AgentMessages.Text(now.App, MaxApp);
        var title = AgentMessages.Text(now.Title, MaxTitle);
        var artist = AgentMessages.Text(now.Artist, MaxArtist);
        var album = AgentMessages.Text(now.Album, MaxAlbum);
        if (app.Length > 0) o["app"] = app;
        o["title"] = title.Length > 0 ? title : "-";
        if (artist.Length > 0) o["artist"] = artist;
        if (album.Length > 0) o["album"] = album;
        o["playing"] = now.Playing;
        var duration = now.DurationMs is > 0 ? now.DurationMs : null;
        if (duration is { } d)
            o["durationMs"] = d;
        if (now.PositionMs is { } p)
            o["positionMs"] = Math.Clamp(p, 0, duration ?? long.MaxValue);
        if (artId is { } id)
            o["artId"] = id;
        return o;
    }

    /// <summary>The cover when there is one the Pi can take, else null.</summary>
    public static byte[]? UsableArt(MediaNow? now) => now?.Art is { Length: > 0 } art && art.Length <= MaxArtBytes ? art : null;

    public static IReadOnlyList<JsonObject> Art(int artId, byte[] art)
    {
        var frames = new List<JsonObject>();
        for (var offset = 0; offset < art.Length; offset += ArtChunkBytes)
        {
            var count = Math.Min(ArtChunkBytes, art.Length - offset);
            frames.Add(new JsonObject
            {
                ["type"] = "media.art",
                ["artId"] = artId,
                ["seq"] = frames.Count,
                ["last"] = offset + count >= art.Length,
                ["data"] = Convert.ToBase64String(art, offset, count),
            });
        }
        return frames;
    }
}
