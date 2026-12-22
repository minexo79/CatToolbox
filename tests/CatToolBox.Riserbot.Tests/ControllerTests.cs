using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Riserbot.Tests;

public sealed class ControllerTests : IDisposable
{
    private sealed class Control : IPcControl
    {
        public List<string> Calls { get; } = [];
        public Levels Levels() => new(10, 20, false, 30, false);
        public void SetVolume(int p) => Calls.Add($"volume {p}");
        public void SetBrightness(int p) => Calls.Add($"brightness {p}");
        public void SetMic(int p) => Calls.Add($"mic {p}");
        public void SetMicMuted(bool m) => Calls.Add($"micMute {m}");
        public void SendKeys(IReadOnlyList<string> k) => Calls.Add("keys " + string.Join('+', k));
        public void Power(PowerAction a) => Calls.Add($"power {a}");
    }

    private sealed class Apps : IAppLauncher
    {
        public bool Exists(string path) => path != "missing";
        public bool Open(string path, IReadOnlyList<string> args) => path != "broken";
    }

    private sealed class Media : IMediaControl
    {
        public List<MediaAction> Calls { get; } = [];
        public Task<bool> ControlAsync(MediaAction action) { lock (Calls) Calls.Add(action); return Task.FromResult(true); }
    }

    private sealed class Store(params LauncherApp[] apps) : ILauncherStore
    {
        public IReadOnlyList<LauncherApp> Apps { get; set; } = apps;
        public event EventHandler? Changed;
        public bool Save(IReadOnlyList<LauncherApp> a) { Apps = a; Changed?.Invoke(this, EventArgs.Empty); return true; }
        public int ImportFrom(string path) => 0;
    }

    private readonly FakeRiserbotd _server = new();
    private readonly AgentClient _client = new();
    private readonly Control _control = new();
    private readonly Store _store = new(new("ok", "Ok", "apps", "calc.exe"), new("gone", "Gone", "apps", "missing"), new("bad", "Bad", "apps", "broken"));
    private readonly Media _media = new();
    private readonly AgentController _controller;

    public ControllerTests() =>
        _controller = new AgentController(_client, _control, _store, new Apps(), _media, NullLogger<AgentController>.Instance);

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    private async Task ConnectAsync()
    {
        _client.Open(_server.Uri, "123456789");
        Assert.True(await _server.WaitAsync(() => _server.Messages.Any(m => (string?)m["type"] == "launcher.catalog")));
    }

    private JsonObject? Last(string type) => _server.Messages.LastOrDefault(m => (string?)m["type"] == type);

    [Fact]
    public async Task Going_online_sends_levels_and_the_catalog_without_paths()
    {
        await ConnectAsync();
        Assert.Equal(10, (int?)Last("levels")?["volume"]);
        var apps = Last("launcher.catalog")!["apps"]!.AsArray();
        Assert.Equal(3, apps.Count);
        Assert.Null(apps[0]!["path"]);
    }

    [Theory]
    [InlineData("playPause", MediaAction.PlayPause)]
    [InlineData("next", MediaAction.Next)]
    [InlineData("previous", MediaAction.Previous)]
    public async Task Media_control_reaches_the_player(string action, MediaAction expected)
    {
        await ConnectAsync();
        await _server.SendAsync($$"""{"type":"media.control","action":"{{action}}"}""");
        Assert.True(await _server.WaitAsync(() => { lock (_media.Calls) return _media.Calls.SequenceEqual([expected]); }));
    }

    [Fact]
    public async Task An_unknown_media_action_is_ignored()
    {
        await ConnectAsync();
        await _server.SendAsync("""{"type":"media.control","action":"stop"}""");
        await _server.SendAsync("""{"type":"media.control"}""");
        await _server.SendAsync("""{"type":"media.control","action":"next"}""");
        Assert.True(await _server.WaitAsync(() => { lock (_media.Calls) return _media.Calls.Count > 0; }));
        Assert.Equal([MediaAction.Next], _media.Calls);
    }

    [Theory]
    [InlineData("""{"type":"volume","value":40}""", "volume 40")]
    [InlineData("""{"type":"brightness","value":0}""", "brightness 0")]
    [InlineData("""{"type":"mic","value":100}""", "mic 100")]
    [InlineData("""{"type":"micMute","muted":true}""", "micMute True")]
    [InlineData("""{"type":"keys","keys":"win+shift+s"}""", "keys win+shift+s")]
    [InlineData("""{"type":"power","action":"lock"}""", "power Lock")]
    [InlineData("""{"type":"power","action":"shutdown"}""", "power Shutdown")]
    public async Task A_command_calls_the_control(string json, string call)
    {
        await ConnectAsync();
        await _server.SendAsync(json);
        Assert.True(await _server.WaitAsync(() => _control.Calls.Contains(call)));
    }

    [Theory]
    [InlineData("""{"type":"volume","value":101}""")]
    [InlineData("""{"type":"volume","value":1.5}""")]
    [InlineData("""{"type":"volume","value":"5"}""")]
    [InlineData("""{"type":"keys","keys":"ctrl+ctrl+a"}""")]
    [InlineData("""{"type":"power","action":"1"}""")]
    [InlineData("""{"type":"power","action":"Lock"}""")]
    [InlineData("""{"type":"unknown"}""")]
    [InlineData("""{"type":"micMute","muted":"yes"}""")]
    public async Task A_bad_command_is_ignored(string json)
    {
        await ConnectAsync();
        await _server.SendAsync(json);
        await _server.SendAsync("""{"type":"volume","value":7}""");   // a later good one still works
        Assert.True(await _server.WaitAsync(() => _control.Calls.Contains("volume 7")));
        Assert.Equal(["volume 7"], _control.Calls);
    }

    [Theory]
    [InlineData("ok", true, null)]
    [InlineData("nope", false, "unknown_id")]
    [InlineData("gone", false, "not_found")]
    [InlineData("bad", false, "spawn_failed")]
    public async Task Launch_replies_with_the_result(string id, bool ok, string? error)
    {
        await ConnectAsync();
        await _server.SendAsync($$"""{"type":"app.launch","id":"{{id}}"}""");
        Assert.True(await _server.WaitAsync(() => Last("app.launch.result") is not null));
        var r = Last("app.launch.result")!;
        Assert.Equal(ok, (bool?)r["ok"]);
        Assert.Equal(error, (string?)r["error"]);
    }

    [Fact]
    public async Task A_changed_list_is_sent_again()
    {
        await ConnectAsync();
        _store.Save([new LauncherApp("n", "N", "apps", "x")]);
        Assert.True(await _server.WaitAsync(() => _server.Messages.Count(m => (string?)m["type"] == "launcher.catalog") == 2));
    }

    [Fact]
    public async Task A_catalog_over_4096_bytes_is_cut_from_the_end()
    {
        var long24 = Enumerable.Range(0, 24).Select(i => new LauncherApp($"app{i}", new string('長', 60), "apps", "x")).ToArray();
        _store.Apps = long24;
        await ConnectAsync();
        var sent = Last("launcher.catalog")!["apps"]!.AsArray();
        Assert.InRange(sent.Count, 1, 23);
        Assert.Equal("app0", (string?)sent[0]!["id"]);
    }
}
