using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Riserbot;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Riserbot;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Riserbot.Tests;

public sealed class RulesTests : IDisposable
{
    private readonly TempRoot _root = new();
    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData("win+shift+s", true)]
    [InlineData("volumemute", true)]
    [InlineData("f24", true)]
    [InlineData("ctrl+shift+alt+a", true)]
    [InlineData("ctrl+ctrl+a", false)]
    [InlineData("a+ctrl", false)]
    [InlineData("ctrl+shift+alt+win+a", false)]
    [InlineData("", false)]
    [InlineData("Ctrl+A", false)]
    [InlineData("f25", false)]
    [InlineData("f0", false)]
    public void Key_combinations(string text, bool ok) => Assert.Equal(ok, KeyCombo.TryParse(text, out _));

    [Theory]
    [InlineData("12345678", true)]
    [InlineData("1234567", false)]
    [InlineData("has space", false)]
    [InlineData("密碼密碼密碼密碼", false)]
    public void Tokens(string token, bool ok) => Assert.Equal(ok, RiserbotSettings.IsValidToken(token));

    [Fact]
    public void Token_length_limit_is_63()
    {
        Assert.True(RiserbotSettings.IsValidToken(new string('a', 63)));
        Assert.False(RiserbotSettings.IsValidToken(new string('a', 64)));
    }

    [Fact]
    public void Settings_are_normalized_and_make_an_agent_address()
    {
        var s = new RiserbotSettings { Host = "  ", Port = 70000 }.Normalize();
        Assert.Equal("riserbot.local", s.Host);
        Assert.Equal(65535, s.Port);
        Assert.Equal("ws://192.168.1.2:8000/ws/agent", new RiserbotSettings { Host = "192.168.1.2" }.AgentUri?.ToString());
        Assert.Null(new RiserbotSettings { Host = "bad host!" }.AgentUri);
    }

    [Fact]
    public void The_swupdate_port_defaults_to_8080_and_is_clamped()
    {
        Assert.Equal(8080, new RiserbotSettings().SwUpdatePort);
        Assert.Equal(1, new RiserbotSettings { SwUpdatePort = 0 }.Normalize().SwUpdatePort);
        Assert.Equal(65535, new RiserbotSettings { SwUpdatePort = 70000 }.Normalize().SwUpdatePort);
    }

    [Fact]
    public void The_swupdate_port_survives_a_save_and_load()
    {
        Settings().Store.Update(new RiserbotSettings { SwUpdatePort = 9090 });
        Assert.Equal(9090, Settings().Store.Current.SwUpdatePort);
    }

    [Fact]
    public void Launcher_entries_are_checked()
    {
        Assert.True(new LauncherApp("calc", "Calc", "calc", "calc.exe").IsValid);
        Assert.False(new LauncherApp("Calc", "Calc", "calc", "calc.exe").IsValid);
        Assert.False(new LauncherApp("calc", new string('x', 25), "calc", "calc.exe").IsValid);
        Assert.True(LauncherApp.IsUri("steam://open/main"));
        Assert.False(LauncherApp.IsUri(@"C:\x.exe"));
    }

    private SettingsStoreBundle Settings() => new(_root.Paths);

    private sealed class SettingsStoreBundle(IAppPaths paths)
    {
        public RiserbotSettingsStore Store { get; } = new(
            new JsonSettingsService(paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance), new CatToolBox.Infrastructure.Calendar.DpapiSecretStore(paths, NullLogger<CatToolBox.Infrastructure.Calendar.DpapiSecretStore>.Instance));
    }

    [Fact]
    public void The_token_is_stored_encrypted_and_never_in_settings_json()
    {
        var store = Settings().Store;
        store.Update(new RiserbotSettings { Enabled = true });
        Assert.True(store.SetToken("123456789"));
        var secret = File.ReadAllText(Path.Combine(_root.Paths.SecretsDirectory, "riserbot-token"));
        Assert.DoesNotContain("123456789", secret);
        Assert.DoesNotContain("123456789", File.ReadAllText(_root.Paths.SettingsPath));
        Assert.Equal("123456789", Settings().Store.Token);
    }

    [Fact]
    public void An_invalid_token_is_refused_and_the_old_one_stays()
    {
        var store = Settings().Store;
        store.SetToken("123456789");
        Assert.False(store.SetToken("short"));
        Assert.Equal("123456789", store.Token);
        Assert.True(store.SetToken(""));
        Assert.Equal("", store.Token);
    }

    [Fact]
    public void A_corrupt_token_file_reads_as_empty()
    {
        Directory.CreateDirectory(_root.Paths.SecretsDirectory);
        File.WriteAllText(Path.Combine(_root.Paths.SecretsDirectory, "riserbot-token"), "not base64 !!");
        Assert.Equal("", Settings().Store.Token);
    }

    private LauncherStore Launcher() => new(_root.Paths, TimeProvider.System, NullLogger<LauncherStore>.Instance);

    [Fact]
    public void The_launcher_list_round_trips_and_refuses_bad_lists()
    {
        var store = Launcher();
        var apps = Enumerable.Range(0, 24).Select(i => new LauncherApp($"a{i}", $"A{i}", "apps", "calc.exe")).ToList();
        Assert.True(store.Save(apps));
        Assert.Equal(24, Launcher().Apps.Count);
        Assert.False(store.Save([.. apps, new LauncherApp("x", "X", "apps", "calc.exe")]));
        Assert.False(store.Save([apps[0], apps[0]]));
        Assert.Equal(24, Launcher().Apps.Count);
    }

    [Fact]
    public void A_corrupt_launcher_file_is_kept_aside_and_the_list_is_empty()
    {
        Directory.CreateDirectory(_root.Paths.RiserbotDirectory);
        File.WriteAllText(Path.Combine(_root.Paths.RiserbotDirectory, "launcher.json"), "{ nope");
        Assert.Empty(Launcher().Apps);
        Assert.Contains(Directory.GetFiles(_root.Paths.RiserbotDirectory), f => f.Contains(".corrupt-"));
    }

    [Fact]
    public void Import_skips_bad_entries_and_known_ids()
    {
        var store = Launcher();
        store.Save([new LauncherApp("calc", "Calc", "calc", "calc.exe")]);
        var old = Path.Combine(_root.Paths.Root, "old.json");
        File.WriteAllText(old, """[{"id":"calc","name":"x","icon":"calc","path":"x"},{"id":"note","name":"Notes","icon":"note","path":"notepad.exe","args":["a.txt"]},{"id":"BAD","name":"b","icon":"i","path":"p"}]""");
        Assert.Equal(1, store.ImportFrom(old));
        Assert.Equal(["calc", "note"], store.Apps.Select(a => a.Id));
    }
}
