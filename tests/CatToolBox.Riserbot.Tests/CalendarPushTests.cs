using System.Text;
using System.Text.Json.Nodes;
using CatToolBox.Core.Calendar;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Riserbot.Tests;

public sealed class CalendarFramesTests
{
    private static CalendarEvent[] Long(int n) =>
        [.. Enumerable.Range(0, n).Select(i => new CalendarEvent(new string('會', 80), 1000 + i, 2000 + i, "google", false))];

    [Fact]
    public void No_events_is_one_empty_last_frame() =>
        Assert.Equal(["""{"type":"calendar.events","seq":0,"last":true,"sources":[],"events":[]}"""],
            CalendarFrames.Build(new CalendarSnapshot([], [])).Select(WireJson.ToWire));

    [Fact]
    public void An_event_has_exactly_the_protocol_fields() =>
        Assert.Equal("""{"type":"calendar.events","seq":0,"last":true,"sources":["google","outlook"],"events":[{"title":"週會","startMs":1797386400000,"endMs":1797390000000,"source":"google","allDay":false}]}""",
            WireJson.ToWire(CalendarFrames.Build(new CalendarSnapshot(["google", "outlook"], [new("週會", 1797386400000, 1797390000000, "google", false)])).Single()));

    [Fact]
    public void A_hundred_long_chinese_titles_split_by_bytes_with_consecutive_seq()
    {
        var frames = CalendarFrames.Build(new CalendarSnapshot(["google"], Long(100)));
        Assert.True(frames.Count > 1);
        Assert.All(frames, f => Assert.True(Encoding.UTF8.GetByteCount(WireJson.ToWire(f)) <= 4096));
        Assert.Equal(Enumerable.Range(0, frames.Count), frames.Select(f => (int)f["seq"]!));
        Assert.Equal([.. Enumerable.Repeat(false, frames.Count - 1), true], frames.Select(f => (bool)f["last"]!));
        Assert.Equal(Enumerable.Range(0, 100).Select(i => 1000L + i), frames.SelectMany(f => f["events"]!.AsArray()).Select(e => (long)e!["startMs"]!));
    }

    [Fact]
    public void Chinese_and_emoji_frames_have_no_unicode_escapes() =>
        Assert.DoesNotContain("\\u", WireJson.ToWire(CalendarFrames.Build(new CalendarSnapshot(["google"], [new("聚餐 🍜", 1, 2, "google", false)])).Single()));
}

public sealed class CalendarPusherTests : IDisposable
{
    private sealed class Feed : ICalendarFeed
    {
        public CalendarSnapshot? Value;
        public CalendarSnapshot? Snapshot() => Value;
        public event EventHandler? Changed;
        public void Set(CalendarSnapshot value) { Value = value; Changed?.Invoke(this, EventArgs.Empty); }
    }

    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new(new AgentTiming(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), 5));
    private readonly Feed _feed = new();
    private CalendarPusher? _pusher;

    public void Dispose()
    {
        _pusher?.Dispose();
        _client.Dispose();
        _server.Dispose();
    }

    private void Start(int gapMs = 10) =>
        _pusher = new CalendarPusher(_client, _feed, NullLogger<CalendarPusher>.Instance, TimeSpan.FromMilliseconds(gapMs));

    private List<JsonObject> Frames() => [.. _server.Messages.Where(m => (string?)m["type"] == "calendar.events")];

    private static CalendarSnapshot Big(string title = "會") => new(["google"],
        [.. Enumerable.Range(0, 100).Select(i => new CalendarEvent(string.Concat(Enumerable.Repeat(title, 80)), i, i + 1, "google", false))]);

    [Fact]
    public async Task The_cached_list_is_pushed_when_the_link_comes_up()
    {
        _feed.Value = new(["outlook"], [new("牙醫", 1, 2, "outlook", false)]);
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count == 1));
        Assert.Equal("牙醫", (string?)Frames()[0]["events"]![0]!["title"]);
    }

    [Fact]
    public async Task Without_a_cache_nothing_is_pushed_until_the_first_fetch_finishes()
    {
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
        await Task.Delay(300);
        Assert.Empty(Frames());
        _feed.Set(new(["google"], []));
        Assert.True(await _server.WaitAsync(() => Frames().Count == 1));
    }

    [Fact]
    public async Task A_change_while_online_is_pushed()
    {
        _feed.Value = new(["google"], []);
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count == 1));
        _feed.Set(new([], []));
        Assert.True(await _server.WaitAsync(() => Frames().Count == 2));
        Assert.Empty(Frames()[1]["sources"]!.AsArray());
    }

    [Fact]
    public async Task New_data_during_a_batch_waits_for_the_batch_to_finish()
    {
        _feed.Value = Big();
        var expected = CalendarFrames.Build(Big()).Count;
        Start(gapMs: 60);
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count >= 1));
        _feed.Set(new([], []));
        Assert.True(await _server.WaitAsync(() => Frames().Count == expected + 1, 15000));
        var frames = Frames();
        Assert.True((bool)frames[expected - 1]["last"]!);
        Assert.Equal(0, (int)frames[expected]["seq"]!);
    }

    [Fact]
    public async Task A_reconnect_resends_the_list_from_seq_0()
    {
        _feed.Value = new(["google"], [new("週會", 1, 2, "google", false)]);
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count == 1));
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count == 2));
        Assert.All(Frames(), f => Assert.Equal(0, (int)f["seq"]!));
    }

    [Fact]
    public async Task Other_messages_get_through_between_the_frames()
    {
        _feed.Value = Big();
        Start(gapMs: 100);
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count >= 1));
        Assert.True(_client.Send(AgentMessages.Status(new PcSample(1, 1, 1, 1, 1, 1, 1, 1))));
        Assert.True(await _server.WaitAsync(() => Frames().Any(f => (bool)f["last"]!), 15000));
        var types = _server.Messages.Select(m => (string?)m["type"]).ToList();
        Assert.InRange(types.IndexOf("status"), 0, types.LastIndexOf("calendar.events") - 1);
    }

    [Fact]
    public async Task An_old_pi_answering_bad_type_keeps_the_connection()
    {
        var codes = new List<string>();
        _client.ErrorReceived += codes.Add;
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
        await _server.SendAsync("""{"type":"error","code":"bad_type"}""");
        Assert.True(await _server.WaitAsync(() => codes.Contains("bad_type")));
        Assert.Equal(AgentState.Online, _client.State);
        Assert.Equal(1, _server.Connections);
    }
}
