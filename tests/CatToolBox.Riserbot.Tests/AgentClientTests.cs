using System.Text.Json.Nodes;

namespace CatToolBox.Riserbot.Tests;

public sealed class AgentClientTests : IDisposable
{
    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new(TestTiming.Quick, "9.9");

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    private async Task<bool> OnlineAsync() => await _server.WaitAsync(() => _client.State == AgentState.Online);

    [Fact]
    public async Task Hello_is_the_first_message_with_proto_1_client_and_token()
    {
        _client.Open(_server.Uri, "123456789");
        Assert.True(await OnlineAsync());
        var hello = _server.Messages[0];
        Assert.Equal("hello", (string?)hello["type"]);
        Assert.Equal(1, (int?)hello["proto"]);
        Assert.Equal("riserbot-desktop", (string?)hello["client"]);
        Assert.Equal("123456789", (string?)hello["token"]);
        Assert.Equal("9.9", (string?)hello["version"]);
    }

    [Fact]
    public async Task Info_is_sent_once_after_the_ack()
    {
        _client.SetPcInfo(new PcInfo("PC", "cpu", "gpu", "os"));
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _server.Messages.Any(m => (string?)m["type"] == "info")));
        Assert.Single(_server.Messages, m => (string?)m["type"] == "info");
    }

    [Fact]
    public async Task A_protocol_mismatch_stops_retrying_and_says_why()
    {
        _server.ReplyToHello = """{"type":"error","code":"proto_mismatch"}""";
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.Error == "proto_mismatch"));
        Assert.Equal(AgentState.Idle, _client.State);
        await Task.Delay(800);
        Assert.Equal(1, _server.Connections);
    }

    [Fact]
    public async Task A_wrong_token_says_why_and_is_retried()
    {
        _server.ReplyToHello = """{"type":"error","code":"auth_failed"}""";
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.Error == "auth_failed"));
        Assert.Equal(AgentState.Idle, _client.State);
        Assert.True(await _server.WaitAsync(() => _server.Connections >= 2));
        Assert.Equal("auth_failed", _client.Error);
    }

    [Fact]
    public async Task Reconnects_when_the_server_drops_the_connection()
    {
        _server.DropAfterHello = true;
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _server.Connections >= 2));
        Assert.NotEqual(AgentState.Idle, _client.State);
    }

    [Fact]
    public async Task Reconnects_when_the_send_side_gives_up_first()
    {
        // A failing write ends the attempt from the pump side (it cancels the attempt); that must lead to a retry,
        // not to a client that still says Online but has stopped sending. A real socket write cannot be made to fail first on demand, so the Traffic hook (called just before the write)
        // throws the same WebSocketException; this covers the pump's cancel path, not the socket itself.
        var failed = false;
        _client.Traffic += (sent, text) =>
        {
            if (sent && !failed && text.Contains("\"status\""))
            {
                failed = true;
                throw new System.Net.WebSockets.WebSocketException("the Pi is gone");
            }
        };
        _client.Open(_server.Uri, "123456789");
        Assert.True(await OnlineAsync());
        _client.Send(new JsonObject { ["type"] = "status" });
        Assert.True(await _server.WaitAsync(() => _server.Connections >= 2 && _client.State == AgentState.Online),
            $"stuck in {_client.State} (connections {_server.Connections}) after a failed send");
        Assert.True(_client.Send(new JsonObject { ["type"] = "status" }));
    }

    [Fact]
    public async Task Reconnects_when_an_event_subscriber_throws()
    {
        var thrown = false;
        _client.Traffic += (sent, text) =>
        {
            if (!sent && !thrown && text.Contains("hello.ack"))
            {
                thrown = true;
                throw new InvalidOperationException("a subscriber failed");
            }
        };
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _server.Connections >= 2 && _client.State == AgentState.Online),
            $"stopped retrying in {_client.State} (connections {_server.Connections})");
    }

    [Fact]
    public async Task Notices_a_link_that_went_silent_without_closing_and_reconnects()
    {
        // Pulling the Pi's power sends neither FIN nor RST: the socket just stops answering.
        using var proxy = new FreezableProxy(_server.Uri.Port);
        using var client = new AgentClient(new AgentTiming(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), 5), "9.9");
        client.Open(new Uri($"ws://127.0.0.1:{proxy.Port}/ws/agent"), "123456789");
        Assert.True(await _server.WaitAsync(() => client.State == AgentState.Online), $"never online via proxy: {client.State} {client.Error} conns={_server.Connections}");
        proxy.Frozen = true;
        Assert.True(await _server.WaitAsync(() => client.State != AgentState.Online, 8000), "still Online on a dead link");
        proxy.Frozen = false;
        // the old half-dead connection is gone; a new attempt must get through
        Assert.True(await _server.WaitAsync(() => client.State == AgentState.Online && _server.Connections >= 2, 8000),
            $"no reconnect (state {client.State}, error {client.Error}, connections {_server.Connections})");
    }

    [Fact]
    public async Task Retries_when_hello_is_never_acknowledged()
    {
        _server.ReplyToHello = null;
        using var client = new AgentClient(TestTiming.Quick with { HelloTimeout = TimeSpan.FromSeconds(1) }, "9.9");
        client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _server.Connections >= 2, 8000));
    }

    [Fact]
    public async Task Unreachable_server_keeps_trying_and_reports_it()
    {
        var uri = _server.Uri;
        _server.Dispose();
        _client.Open(uri, "123456789");
        // A closed port may refuse at once (unreachable) or leave the handshake unanswered (timeout); both keep retrying.
        Assert.True(await _server.WaitAsync(() => _client.Error is "unreachable" or "timeout"));
        Assert.Equal(AgentState.Connecting, _client.State);
    }

    [Fact]
    public async Task Open_again_closes_the_first_connection()
    {
        _client.Open(_server.Uri, "123456789");
        Assert.True(await OnlineAsync());
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _server.Connections == 2 && _client.State == AgentState.Online));
        Assert.Equal(2, _server.Messages.Count(m => (string?)m["type"] == "hello"));
    }

    [Fact]
    public async Task Send_refuses_a_message_over_4096_bytes_and_stays_connected()
    {
        _client.Open(_server.Uri, "123456789");
        Assert.True(await OnlineAsync());
        Assert.False(_client.Send(new JsonObject { ["type"] = "x", ["pad"] = new string('a', 5000) }));
        Assert.True(_client.Send(new JsonObject { ["type"] = "levels" }));
        Assert.Equal(AgentState.Online, _client.State);
    }

    [Fact]
    public void Send_while_not_online_returns_false() => Assert.False(_client.Send(new JsonObject { ["type"] = "levels" }));

    [Fact]
    public async Task Traffic_never_contains_the_token_and_commands_are_passed_on()
    {
        var texts = new List<string>();
        var commands = new List<JsonObject>();
        _client.Traffic += (_, t) => texts.Add(t);
        _client.MessageReceived += commands.Add;
        _client.Open(_server.Uri, "tok-123456789");
        Assert.True(await OnlineAsync());
        await _server.SendAsync("""{"type":"volume","value":40}""");
        Assert.True(await _server.WaitAsync(() => commands.Count == 1));
        Assert.DoesNotContain(texts, t => t.Contains("tok-123456789"));
        Assert.Contains(texts, t => t.Contains("\"token\":\"***\""));
        Assert.Equal("volume", (string?)commands[0]["type"]);
    }
}
