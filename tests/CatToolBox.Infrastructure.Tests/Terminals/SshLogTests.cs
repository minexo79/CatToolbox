using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class SshLogTests
{
    private sealed class MemoryLogger<T> : ILogger<T>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception) + " " + exception);
    }

    private sealed class NoStore : IKnownHostsStore
    {
        public IReadOnlyList<string> Find(string host, int port) => [];
        public void Trust(string host, int port, string fingerprint) { }
    }

    private sealed class NoPrompt : IHostKeyPrompt
    {
        public Task<bool> ConfirmAsync(string host, int port, string fingerprint, IReadOnlyList<string> trusted) => Task.FromResult(false);
    }

    [Fact]
    public async Task Log_never_contains_the_password()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var log = new MemoryLogger<SshTransport>();
        await using var sut = new SshTransport(new SshOptions("127.0.0.1", port, "pi"), new SshCredentials("S3cret-Pw!", "S3cret-Phrase"),
            new NoStore(), new NoPrompt(), log);
        var probe = new TransportProbe(sut);

        await sut.ConnectAsync(CancellationToken.None);

        Assert.Equal(TransportState.Failed, sut.State);
        Assert.NotEmpty(log.Lines);
        Assert.DoesNotContain(log.Lines, l => l.Contains("S3cret"));
        Assert.DoesNotContain(probe.Changes, c => c.ErrorKey?.Contains("S3cret") == true);
    }
}
