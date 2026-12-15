using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class SshHostKeyTests
{
    private sealed class Store : IKnownHostsStore
    {
        public Dictionary<string, string> Known { get; } = new();
        public List<string> Trusted { get; } = [];
        public string? Find(string host, int port) => Known.GetValueOrDefault($"{host}:{port}");
        public void Trust(string host, int port, string fingerprint) => Trusted.Add($"{host}:{port}={fingerprint}");
    }

    private sealed class Prompt(bool answer) : IHostKeyPrompt
    {
        public int Calls { get; private set; }
        public Task<bool> ConfirmAsync(string host, int port, string fingerprint)
        {
            Calls++;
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
    public async Task Known_but_different_is_refused_and_the_user_is_not_asked()
    {
        var store = new Store { Known = { ["h:22"] = "SHA256:a" } };
        var prompt = new Prompt(true);
        Assert.Equal("Terminal.Error.HostKeyChanged", await SshTransport.CheckHostKeyAsync("h", 22, "SHA256:b", store, prompt));
        Assert.Equal(0, prompt.Calls);
        Assert.Empty(store.Trusted);
    }

    [Fact]
    public async Task Unknown_and_confirmed_is_trusted()
    {
        var store = new Store();
        var prompt = new Prompt(true);
        Assert.Null(await SshTransport.CheckHostKeyAsync("h", 22, "SHA256:a", store, prompt));
        Assert.Equal(1, prompt.Calls);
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
