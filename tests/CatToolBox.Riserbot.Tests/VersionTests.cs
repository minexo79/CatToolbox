namespace CatToolBox.Riserbot.Tests;

public sealed class VersionTests : IDisposable
{
    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new(new AgentTiming(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), 5));

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    private async Task OnlineAsync(string ack = """{"type":"hello.ack","proto":1,"version":"0.1.0"}""")
    {
        _server.ReplyToHello = ack;
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
    }

    [Fact]
    public async Task The_backend_version_comes_from_hello_ack_and_is_known_when_online_is_announced()
    {
        string? seen = null;
        _client.StateChanged += (_, _) => { if (_client.State == AgentState.Online) seen = _client.BackendVersion; };
        await OnlineAsync();
        Assert.True(await _server.WaitAsync(() => seen == "0.1.0"));
    }

    [Fact]
    public async Task An_ack_without_a_version_leaves_it_empty()
    {
        await OnlineAsync("""{"type":"hello.ack","proto":1}""");
        Assert.Equal("", _client.BackendVersion);
    }

    [Theory]
    [InlineData("""{"type":"hello.ack","proto":1,"version":7}""")]
    [InlineData("""{"type":"hello.ack","proto":1,"version":null}""")]
    public async Task A_version_that_is_not_text_is_ignored_and_the_link_still_comes_up(string ack)
    {
        await OnlineAsync(ack);
        Assert.Equal("", _client.BackendVersion);
    }

    [Fact]
    public async Task The_frontend_version_comes_from_ui_info()
    {
        var raised = 0;
        _client.VersionsChanged += (_, _) => raised++;
        await OnlineAsync();
        Assert.Equal("", _client.FrontendVersion);
        await _server.SendAsync("""{"type":"ui.info","version":"0.4.0"}""");
        Assert.True(await _server.WaitAsync(() => _client.FrontendVersion == "0.4.0" && raised == 1));
    }

    [Fact]
    public async Task Ui_info_is_not_passed_on_as_a_command()
    {
        var commands = new List<string?>();
        _client.MessageReceived += m => commands.Add((string?)m["type"]);
        await OnlineAsync();
        await _server.SendAsync("""{"type":"ui.info","version":"0.4.0"}""");
        await _server.SendAsync("""{"type":"volume","value":1}""");
        Assert.True(await _server.WaitAsync(() => commands.Contains("volume")));
        Assert.Equal(["volume"], commands);
    }

    [Fact]
    public async Task Both_are_forgotten_when_the_connection_is_closed()
    {
        await OnlineAsync();
        await _server.SendAsync("""{"type":"ui.info","version":"0.4.0"}""");
        Assert.True(await _server.WaitAsync(() => _client.FrontendVersion == "0.4.0"));
        _client.Close();
        Assert.Equal(("", ""), (_client.BackendVersion, _client.FrontendVersion));
    }
}
