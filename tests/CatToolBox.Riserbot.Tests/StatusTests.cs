using System.Text.Json.Nodes;

namespace CatToolBox.Riserbot.Tests;

public sealed class StatusTests : IDisposable
{
    private static readonly PcSample Sample = new(1, 1, 1, 1, 1, 1, 1, 1, 50, 43, 4285);

    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new(new AgentTiming(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), 5));

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    private async Task OnlineAsync()
    {
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
    }

    private async Task<JsonObject> SendAsync(PcSample sample)
    {
        var before = Statuses().Count;
        Assert.True(_client.SendStatus(sample));
        Assert.True(await _server.WaitAsync(() => Statuses().Count == before + 1));
        return Statuses()[^1];
    }

    private List<JsonObject> Statuses() => [.. _server.Messages.Where(m => (string?)m["type"] == "status")];

    private async Task AnswerBadArgsAsync()
    {
        var seen = false;
        void On(string code) => seen |= code == "bad_args";
        _client.ErrorReceived += On;
        await _server.SendAsync("""{"type":"error","code":"bad_args"}""");
        Assert.True(await _server.WaitAsync(() => seen));
        _client.ErrorReceived -= On;
    }

    [Fact]
    public async Task The_cpu_clock_is_sent_as_cpuMHz()
    {
        await OnlineAsync();
        Assert.Equal(4285, (int?)(await SendAsync(Sample))["cpuMHz"]);
    }

    [Fact]
    public async Task An_unknown_clock_leaves_the_field_out()
    {
        await OnlineAsync();
        Assert.False((await SendAsync(Sample with { CpuMHz = null })).ContainsKey("cpuMHz"));
    }

    [Fact]
    public async Task After_bad_args_the_field_is_left_out_for_the_rest_of_the_connection()
    {
        await OnlineAsync();
        await SendAsync(Sample);
        await AnswerBadArgsAsync();
        Assert.False((await SendAsync(Sample)).ContainsKey("cpuMHz"));
        Assert.False((await SendAsync(Sample)).ContainsKey("cpuMHz"));
    }

    [Fact]
    public async Task Bad_args_before_any_clock_was_sent_is_about_something_else()
    {
        await OnlineAsync();
        await AnswerBadArgsAsync();
        Assert.True((await SendAsync(Sample)).ContainsKey("cpuMHz"));
    }

    [Fact]
    public async Task A_new_connection_tries_the_clock_again()
    {
        await OnlineAsync();
        await SendAsync(Sample);
        await AnswerBadArgsAsync();
        var first = _client.Connection;
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online && _client.Connection > first));
        Assert.True((await SendAsync(Sample)).ContainsKey("cpuMHz"));
    }
}
