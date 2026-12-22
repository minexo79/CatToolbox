using System.Text;
using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Riserbot.Tests;

public sealed class MediaFramesTests
{
    private static MediaNow Track(string title = "逍遙→0", string artist = "Kumachan", bool playing = true, byte[]? art = null, long? dur = 200000, long? pos = 5000) =>
        new("Spotify", title, artist, "", playing, dur, pos, art);

    [Fact]
    public void Nothing_playing_is_just_inactive() =>
        Assert.Equal("""{"type":"media.now","active":false}""", WireJson.ToWire(MediaFrames.Now(null, null)));

    [Fact]
    public void A_track_has_exactly_the_protocol_fields() =>
        Assert.Equal("""{"type":"media.now","active":true,"app":"Spotify","title":"逍遙→0","artist":"Kumachan","playing":true,"durationMs":200000,"positionMs":5000,"artId":7}""",
            WireJson.ToWire(MediaFrames.Now(Track(), 7)));

    [Fact]
    public void Unknown_parts_are_left_out_and_a_blank_title_gets_a_dash()
    {
        var wire = WireJson.ToWire(MediaFrames.Now(new MediaNow("", "  ", "", "", false, null, null, null), null));
        Assert.Equal("""{"type":"media.now","active":true,"title":"-","playing":false}""", wire);
    }

    [Fact]
    public void Long_text_is_cut()
    {
        var f = MediaFrames.Now(Track(title: new string('會', 300), artist: new string('a', 300)), null);
        Assert.Equal(MediaFrames.MaxTitle, ((string)f["title"]!).Length);
        Assert.Equal(MediaFrames.MaxArtist, ((string)f["artist"]!).Length);
    }

    [Fact]
    public void The_position_stays_inside_the_track()
    {
        Assert.Equal(200000, (long)MediaFrames.Now(Track(pos: 999999), null)["positionMs"]!);
        Assert.Equal(0, (long)MediaFrames.Now(Track(pos: -5), null)["positionMs"]!);
        Assert.Null(MediaFrames.Now(Track(dur: null, pos: 10), null)["durationMs"]);
    }

    [Fact]
    public void Art_is_cut_into_frames_that_fit_and_join_back_to_the_picture()
    {
        var art = Enumerable.Range(0, 9000).Select(i => (byte)(i * 31)).ToArray();
        var frames = MediaFrames.Art(4, art);
        Assert.True(frames.Count > 1);
        Assert.All(frames, f => Assert.True(Encoding.UTF8.GetByteCount(WireJson.ToWire(f)) <= 4096));
        Assert.All(frames, f => { Assert.Equal("media.art", (string)f["type"]!); Assert.Equal(4, (int)f["artId"]!); });
        Assert.Equal(Enumerable.Range(0, frames.Count), frames.Select(f => (int)f["seq"]!));
        Assert.Equal([.. Enumerable.Repeat(false, frames.Count - 1), true], frames.Select(f => (bool)f["last"]!));
        Assert.Equal(art, Convert.FromBase64String(string.Concat(frames.Select(f => (string)f["data"]!))));
    }

    [Fact]
    public void Missing_or_oversized_art_is_not_used()
    {
        Assert.Null(MediaFrames.UsableArt(null));
        Assert.Null(MediaFrames.UsableArt(Track(art: [])));
        Assert.Null(MediaFrames.UsableArt(Track(art: new byte[MediaFrames.MaxArtBytes + 1])));
        Assert.NotNull(MediaFrames.UsableArt(Track(art: new byte[MediaFrames.MaxArtBytes])));
    }
}

public sealed class MediaFeedTests
{
    private sealed class Source : IMediaSource
    {
        public MediaNow? Value;
        public int Reads;
        public Task<MediaNow?> ReadAsync(CancellationToken ct) { Reads++; return Task.FromResult(Value); }
        public event EventHandler? Changed;
        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    }

    private static MediaNow Track(string title, long? pos = 0, bool playing = true) => new("Spotify", title, "A", "", playing, 1000, pos, null);

    private static async Task<bool> Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(20);
        return condition();
    }

    [Fact]
    public async Task The_first_read_gives_a_snapshot_even_when_nothing_plays()
    {
        var source = new Source();
        using var feed = new MediaFeed(source, NullLogger<MediaFeed>.Instance, TimeSpan.FromMilliseconds(20));
        Assert.Null(feed.Snapshot());
        feed.Start();
        Assert.True(await Until(() => feed.Snapshot() is not null));
        Assert.Null(feed.Snapshot()!.Now);
    }

    [Fact]
    public async Task A_burst_of_changes_is_one_read_and_one_notification()
    {
        var source = new Source { Value = Track("a") };
        using var feed = new MediaFeed(source, NullLogger<MediaFeed>.Instance, TimeSpan.FromMilliseconds(50));
        feed.Start();
        Assert.True(await Until(() => feed.Snapshot() is not null));
        var changed = 0;
        feed.Changed += (_, _) => changed++;
        var reads = source.Reads;
        source.Value = Track("b");
        for (var i = 0; i < 5; i++) source.Raise();
        Assert.True(await Until(() => changed == 1));
        await Task.Delay(150);
        Assert.Equal(1, changed);
        Assert.Equal(reads + 1, source.Reads);
        Assert.Equal("b", feed.Snapshot()!.Now!.Title);
    }

    [Fact]
    public async Task Only_a_moving_position_is_not_a_change()
    {
        var source = new Source { Value = Track("a", pos: 1000) };
        using var feed = new MediaFeed(source, NullLogger<MediaFeed>.Instance, TimeSpan.FromMilliseconds(20));
        feed.Start();
        Assert.True(await Until(() => feed.Snapshot() is not null));
        var changed = 0;
        feed.Changed += (_, _) => changed++;
        source.Value = Track("a", pos: 9000);
        source.Raise();
        await Task.Delay(200);
        Assert.Equal(0, changed);
        source.Value = Track("a", pos: 9000, playing: false);
        source.Raise();
        Assert.True(await Until(() => changed == 1));
    }

    [Fact]
    public async Task Stopping_is_a_change_to_nothing()
    {
        var source = new Source { Value = Track("a") };
        using var feed = new MediaFeed(source, NullLogger<MediaFeed>.Instance, TimeSpan.FromMilliseconds(20));
        feed.Start();
        Assert.True(await Until(() => feed.Snapshot() is not null));
        var changed = 0;
        feed.Changed += (_, _) => changed++;
        source.Value = null;
        source.Raise();
        Assert.True(await Until(() => changed == 1));
        Assert.Null(feed.Snapshot()!.Now);
    }
}

public sealed class MediaPusherTests : IDisposable
{
    private sealed class Feed : IMediaFeed
    {
        public MediaSnapshot? Value;
        public MediaSnapshot? Snapshot() => Value;
        public event EventHandler? Changed;
        public void Set(MediaSnapshot value) { Value = value; Changed?.Invoke(this, EventArgs.Empty); }
    }

    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new(new AgentTiming(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), 5));
    private readonly Feed _feed = new();
    private MediaPusher? _pusher;

    public void Dispose()
    {
        _pusher?.Dispose();
        _client.Dispose();
        _server.Dispose();
    }

    private void Start() => _pusher = new MediaPusher(_client, _feed, NullLogger<MediaPusher>.Instance, TimeSpan.FromMilliseconds(10));

    private List<JsonObject> Now() => [.. _server.Messages.Where(m => (string?)m["type"] == "media.now")];
    private List<JsonObject> Art() => [.. _server.Messages.Where(m => (string?)m["type"] == "media.art")];

    private static MediaSnapshot Playing(string title, byte[]? art = null, bool playing = true) =>
        new(new MediaNow("Spotify", title, "A", "", playing, 1000, 0, art));

    [Fact]
    public async Task The_track_is_pushed_when_the_link_comes_up()
    {
        _feed.Value = Playing("a");
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Now().Count == 1));
        Assert.Equal("a", (string?)Now()[0]["title"]);
        Assert.Empty(Art());
    }

    [Fact]
    public async Task Without_a_first_read_nothing_is_pushed()
    {
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
        await Task.Delay(300);
        Assert.Empty(Now());
        _feed.Set(new MediaSnapshot(null));
        Assert.True(await _server.WaitAsync(() => Now().Count == 1));
        Assert.False((bool)Now()[0]["active"]!);
    }

    [Fact]
    public async Task Art_follows_the_track_message_with_the_same_id_and_is_not_resent_for_a_pause()
    {
        var art = new byte[6000];
        _feed.Value = Playing("a", art);
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Art().Count >= 2 && Art().Last()["last"]!.GetValue<bool>()));
        var id = (int)Now()[0]["artId"]!;
        Assert.All(Art(), f => Assert.Equal(id, (int)f["artId"]!));
        var artFrames = Art().Count;

        _feed.Set(Playing("a", art, playing: false));   // same picture, only paused
        Assert.True(await _server.WaitAsync(() => Now().Count == 2));
        await Task.Delay(150);
        Assert.Equal(artFrames, Art().Count);
        Assert.Equal(id, (int)Now()[1]["artId"]!);
        Assert.False((bool)Now()[1]["playing"]!);

        _feed.Set(Playing("b", new byte[6000]));   // a new picture
        Assert.True(await _server.WaitAsync(() => Now().Count == 3 && Art().Count > artFrames && Art().Last()["last"]!.GetValue<bool>()));
        Assert.NotEqual(id, (int)Now()[2]["artId"]!);
    }

    [Fact]
    public async Task A_reconnect_sends_the_track_and_its_art_again()
    {
        _feed.Value = Playing("a", new byte[3000]);
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Now().Count == 1 && Art().Count >= 1 && Art().Last()["last"]!.GetValue<bool>()));
        var artFrames = Art().Count;
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Now().Count == 2 && Art().Count == artFrames * 2));
    }
}
