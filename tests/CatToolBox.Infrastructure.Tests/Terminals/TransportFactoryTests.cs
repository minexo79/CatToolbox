using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class TransportFactoryTests
{
    private sealed class NoStore : IKnownHostsStore
    {
        public IReadOnlyList<string> Find(string host, int port) => [];
        public void Trust(string host, int port, string fingerprint) { }
    }

    private sealed class NoPrompt : IHostKeyPrompt
    {
        public Task<bool> ConfirmAsync(string host, int port, string fingerprint, IReadOnlyList<string> trusted) => Task.FromResult(false);
    }

    private static TransportFactory Create() => new(new NoStore(), new NoPrompt(), NullLoggerFactory.Instance);

    [Fact]
    public async Task Each_options_type_gets_its_transport()
    {
        var f = Create();
        await using var serial = f.Create(new SerialOptions(), null);
        await using var tcp = f.Create(new TcpOptions(), null);
        await using var udp = f.Create(new UdpOptions(), null);
        await using var ssh = f.Create(new SshOptions(), new SshCredentials("pw", null));
        Assert.IsType<SerialTransport>(serial);
        Assert.IsType<TcpTransport>(tcp);
        Assert.IsType<UdpTransport>(udp);
        Assert.IsType<SshTransport>(ssh);
    }

    [Fact]
    public async Task Ssh_without_credentials_can_still_be_created()
    {
        await using var ssh = Create().Create(new SshOptions("h", 22, "u", SshAuth.Password), null);
        Assert.IsType<SshTransport>(ssh);
    }
}
