using System.Text;
using System.Text.Json.Nodes;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Riserbot.Tests;

public sealed class TodoFramesTests
{
    private static TodoPushItem Item(string title, Priority p = Priority.Normal, bool inProgress = false, long? due = null) => new(title, p, inProgress, due);

    [Fact]
    public void No_todos_is_one_empty_last_frame() =>
        Assert.Equal(["""{"type":"todo.list","seq":0,"last":true,"todos":[]}"""],
            TodoFrames.Build(new TodoSnapshot([])).Select(WireJson.ToWire));

    [Fact]
    public void A_todo_has_exactly_the_protocol_fields() =>
        Assert.Equal("""{"type":"todo.list","seq":0,"last":true,"todos":[{"title":"買牛奶","priority":"urgent","status":"inProgress","dueMs":1797386400000},{"title":"寫日記","priority":"low","status":"todo"}]}""",
            WireJson.ToWire(TodoFrames.Build(new TodoSnapshot([Item("買牛奶", Priority.Urgent, true, 1797386400000), Item("寫日記", Priority.Low)])).Single()));

    [Fact]
    public void Long_titles_are_cut_and_blank_ones_get_a_dash()
    {
        var frame = TodoFrames.Build(new TodoSnapshot([Item(new string('會', 200)), Item("  ")])).Single();
        Assert.Equal(80, ((string)frame["todos"]![0]!["title"]!).Length);
        Assert.Equal("-", (string)frame["todos"]![1]!["title"]!);
    }

    [Fact]
    public void At_most_fifty_todos_split_by_bytes_with_consecutive_seq()
    {
        var todos = Enumerable.Range(0, 80).Select(i => Item(new string('會', 80), due: 1000 + i)).ToList();
        var frames = TodoFrames.Build(new TodoSnapshot(todos));
        Assert.True(frames.Count > 1);
        Assert.All(frames, f => Assert.True(Encoding.UTF8.GetByteCount(WireJson.ToWire(f)) <= 4096));
        Assert.Equal(Enumerable.Range(0, frames.Count), frames.Select(f => (int)f["seq"]!));
        Assert.Equal([.. Enumerable.Repeat(false, frames.Count - 1), true], frames.Select(f => (bool)f["last"]!));
        Assert.Equal(Enumerable.Range(0, TodoFrames.MaxTodos).Select(i => 1000L + i), frames.SelectMany(f => f["todos"]!.AsArray()).Select(t => (long)t!["dueMs"]!));
    }

    [Fact]
    public void Emoji_frames_have_no_unicode_escapes() =>
        Assert.DoesNotContain("\\u", WireJson.ToWire(TodoFrames.Build(new TodoSnapshot([Item("聚餐 🍜")])).Single()));
}

public sealed class TodoPusherTests : IDisposable
{
    private sealed class Feed : ITodoFeed
    {
        public TodoSnapshot? Value;
        public TodoSnapshot? Snapshot() => Value;
        public event EventHandler? Changed;
        public void Set(TodoSnapshot value) { Value = value; Changed?.Invoke(this, EventArgs.Empty); }
    }

    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new(new AgentTiming(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), 5));
    private readonly Feed _feed = new();
    private TodoPusher? _pusher;

    public void Dispose()
    {
        _pusher?.Dispose();
        _client.Dispose();
        _server.Dispose();
    }

    private void Start() => _pusher = new TodoPusher(_client, _feed, NullLogger<TodoPusher>.Instance, TimeSpan.FromMilliseconds(10));

    private List<JsonObject> Frames() => [.. _server.Messages.Where(m => (string?)m["type"] == "todo.list")];

    [Fact]
    public async Task The_list_is_pushed_when_the_link_comes_up()
    {
        _feed.Value = new([new("買牛奶", Priority.High, false, null)]);
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count == 1));
        Assert.Equal("買牛奶", (string?)Frames()[0]["todos"]![0]!["title"]);
    }

    [Fact]
    public async Task Without_a_first_load_nothing_is_pushed()
    {
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
        await Task.Delay(300);
        Assert.Empty(Frames());
        _feed.Set(new([]));
        Assert.True(await _server.WaitAsync(() => Frames().Count == 1));
    }

    [Fact]
    public async Task A_change_while_online_is_pushed_and_a_reconnect_resends_from_seq_0()
    {
        _feed.Value = new([new("a", Priority.Normal, false, null)]);
        Start();
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count == 1));
        _feed.Set(new([]));
        Assert.True(await _server.WaitAsync(() => Frames().Count == 2));
        Assert.Empty(Frames()[1]["todos"]!.AsArray());
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => Frames().Count == 3));
        Assert.All(Frames(), f => Assert.Equal(0, (int)f["seq"]!));
    }
}
