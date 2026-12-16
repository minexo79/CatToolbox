using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot.Tests;

public sealed class WireJsonTests
{
    [Theory]
    [InlineData("計算機")]
    [InlineData("Steam 🎮")]
    [InlineData("say \"hi\"")]
    [InlineData("C:\\Tools")]
    [InlineData("全形　空白")]
    public void Strings_are_raw_utf8_and_round_trip(string name)
    {
        var wire = WireJson.ToWire(new JsonObject { ["name"] = name });
        // An escaped backslash is the only place a backslash may come before a u.
        Assert.DoesNotContain("\\u", wire.Replace("\\\\", ""));
        Assert.Equal(name, (string?)JsonNode.Parse(wire)!["name"]);
    }

    [Fact]
    public void Control_characters_become_spaces() =>
        Assert.Equal("""{"a":"x y z"}""", WireJson.ToWire(new JsonObject { ["a"] = "x\ny\u0001z" }));

    [Fact]
    public void Numbers_booleans_null_and_nesting_are_plain_json() =>
        Assert.Equal("""{"i":5,"d":1.5,"b":true,"n":null,"a":[1,"台",{}]}""",
            WireJson.ToWire(new JsonObject { ["i"] = 5, ["d"] = 1.5, ["b"] = true, ["n"] = null, ["a"] = new JsonArray(1, "台", new JsonObject()) }));
}

/// <summary>What actually goes over the socket, not only what the helper returns.</summary>
public sealed class WireJsonSocketTests : IDisposable
{
    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new(new AgentTiming(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), 5), "版本🐱");

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    [Fact]
    public async Task Hello_and_later_messages_are_sent_without_unicode_escapes()
    {
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
        Assert.True(_client.Send(AgentMessages.Catalog([new LauncherApp("calc", "計算機 🎮", "calculator", "calc.exe", null)])));
        Assert.True(await _server.WaitAsync(() => _server.Texts.Count >= 2));
        Assert.Contains("版本🐱", _server.Texts[0]);
        Assert.Contains("計算機 🎮", _server.Texts[1]);
        Assert.All(_server.Texts, t => Assert.DoesNotContain("\\u", t));
    }

    [Fact]
    public async Task The_size_limit_counts_the_bytes_really_sent()
    {
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _client.State == AgentState.Online));
        // 900 Chinese characters: 2700 bytes raw, 5400 if escaped.
        Assert.True(_client.Send(new JsonObject { ["type"] = "x", ["pad"] = new string('中', 900) }));
    }
}
