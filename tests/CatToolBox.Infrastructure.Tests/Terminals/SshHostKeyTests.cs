using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class SshHostKeyTests
{
    private sealed class Store : IKnownHostsStore
    {
        public Dictionary<string, string> Known { get; } = new();
        public List<string> Trusted { get; } = [];
        public IReadOnlyList<string> Find(string host, int port) => Known.TryGetValue($"{host}:{port}", out var f) ? [f] : [];
        public void Trust(string host, int port, string fingerprint) => Trusted.Add($"{host}:{port}={fingerprint}");
    }

    private sealed class Prompt(bool answer) : IHostKeyPrompt
    {
        public int Calls { get; private set; }
        public IReadOnlyList<string> Trusted { get; private set; } = [];
        public Task<bool> ConfirmAsync(string host, int port, string fingerprint, IReadOnlyList<string> trusted)
        {
            Calls++;
            Trusted = trusted;
            return Task.FromResult(answer);
        }
    }

    [Fact]
    public async Task Known_and_equal_is_accepted_without_asking()
    {
        var store = new Store { Known = { ["h:22"] = "SHA256:a" } };
        var prompt = new Prompt(true);
        Assert.Null(await SshTransport.CheckHostKeyAsync("h", 22, "SHA256:a", store, prompt));
        Assert.Equal(0, prompt.Calls);
    }

    [Fact]
    public async Task Known_but_different_is_refused_when_the_user_declines()
    {
        var store = new Store { Known = { ["h:22"] = "SHA256:a" } };
        var prompt = new Prompt(false);
        Assert.Equal("Terminal.Error.HostKeyChanged", await SshTransport.CheckHostKeyAsync("h", 22, "SHA256:b", store, prompt));
        Assert.Equal(1, prompt.Calls);
        Assert.Equal(new[] { "SHA256:a" }, prompt.Trusted);
        Assert.Empty(store.Trusted);
    }

    [Fact]
    public async Task Known_but_different_is_trusted_as_well_when_the_user_confirms()
    {
        var store = new Store { Known = { ["h:22"] = "SHA256:a" } };
        Assert.Null(await SshTransport.CheckHostKeyAsync("h", 22, "SHA256:b", store, new Prompt(true)));
        Assert.Equal(new[] { "h:22=SHA256:b" }, store.Trusted);
    }

    [Fact]
    public async Task Unknown_and_confirmed_is_trusted()
    {
        var store = new Store();
        var prompt = new Prompt(true);
        Assert.Null(await SshTransport.CheckHostKeyAsync("h", 22, "SHA256:a", store, prompt));
        Assert.Equal(1, prompt.Calls);
        Assert.Empty(prompt.Trusted);
        Assert.Equal(new[] { "h:22=SHA256:a" }, store.Trusted);
    }

    [Fact]
    public async Task Unknown_and_declined_is_rejected_and_not_trusted()
    {
        var store = new Store();
        Assert.Equal("Terminal.Error.HostKeyRejected", await SshTransport.CheckHostKeyAsync("h", 22, "SHA256:a", store, new Prompt(false)));
        Assert.Empty(store.Trusted);
    }
}
