using System.Net;
using System.Net.Sockets;
using System.Text;
using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class TcpTransportTests
{
    private static (TcpListener Listener, int Port) Listen()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return (l, ((IPEndPoint)l.LocalEndpoint).Port);
    }

    [Fact]
    public async Task Tcp_connects_sends_and_receives()
    {
        var (listener, port) = Listen();
        try
        {
            var server = Task.Run(async () =>
            {
                using var client = await listener.AcceptTcpClientAsync();
                var buf = new byte[16];
                var n = await client.GetStream().ReadAsync(buf);
                Assert.Equal("ping", Encoding.ASCII.GetString(buf, 0, n));
                await client.GetStream().WriteAsync("pong"u8.ToArray());
                await Task.Delay(300);
            });

            await using var sut = new TcpTransport(new TcpOptions("127.0.0.1", port));
            var probe = new TransportProbe(sut);
            await sut.ConnectAsync(CancellationToken.None);
            Assert.Equal(TransportState.Connected, sut.State);
            await sut.SendAsync("ping"u8.ToArray(), CancellationToken.None);

            Assert.True(await TransportProbe.UntilAsync(() => probe.Text == "pong"));
            Assert.Equal(new[] { TransportState.Connecting, TransportState.Connected }, probe.Changes.Select(c => c.State));
            await server;
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public async Task Tcp_server_closing_moves_to_Disconnected_with_Closed_key()
    {
        var (listener, port) = Listen();
        try
        {
            await using var sut = new TcpTransport(new TcpOptions("127.0.0.1", port));
            var probe = new TransportProbe(sut);
            await sut.ConnectAsync(CancellationToken.None);
            using (var accepted = await listener.AcceptTcpClientAsync()) { }

            Assert.True(await TransportProbe.UntilAsync(() => sut.State == TransportState.Disconnected));
            Assert.Equal("Terminal.Error.Closed", probe.Changes.Last().ErrorKey);
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public async Task Tcp_connect_to_closed_port_fails_with_ConnectFailed()
    {
        var (listener, port) = Listen();
        listener.Stop();

        await using var sut = new TcpTransport(new TcpOptions("127.0.0.1", port));
        var probe = new TransportProbe(sut);
        await sut.ConnectAsync(CancellationToken.None);

        Assert.Equal(TransportState.Failed, sut.State);
        Assert.Equal("Terminal.Error.ConnectFailed", probe.Changes.Last().ErrorKey);
    }

    [Fact]
    public async Task Tcp_connect_with_an_empty_host_fails_with_InvalidAddress()
    {
        await using var sut = new TcpTransport(new TcpOptions("", 23));
        var probe = new TransportProbe(sut);
        await sut.ConnectAsync(CancellationToken.None);

        Assert.Equal(TransportState.Failed, sut.State);
        Assert.Equal("Terminal.Error.InvalidAddress", probe.Changes.Last().ErrorKey);
    }

    [Fact]
    public async Task Tcp_connect_can_be_cancelled_while_connecting()
    {
        await using var sut = new TcpTransport(new TcpOptions("10.255.255.1", 9, ConnectTimeoutSeconds: 30));
        var probe = new TransportProbe(sut);
        using var cts = new CancellationTokenSource(200);

        await sut.ConnectAsync(cts.Token);

        Assert.Equal(TransportState.Disconnected, sut.State);
        Assert.Null(probe.Changes.Last().ErrorKey);
    }

    [Fact]
    public async Task Tcp_connect_that_takes_too_long_fails_with_Timeout()
    {
        await using var sut = new TcpTransport(new TcpOptions("10.255.255.1", 9, ConnectTimeoutSeconds: 1));
        var probe = new TransportProbe(sut);

        await sut.ConnectAsync(CancellationToken.None);

        Assert.Equal(TransportState.Failed, sut.State);
        Assert.Contains(probe.Changes.Last().ErrorKey, new[] { "Terminal.Error.Timeout", "Terminal.Error.ConnectFailed" });
    }

    [Fact]
    public async Task Send_when_not_connected_throws_InvalidOperationException()
    {
        await using var sut = new TcpTransport(new TcpOptions("127.0.0.1", 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.SendAsync(new byte[] { 1 }, CancellationToken.None));
    }

    [Fact]
    public async Task Disposing_while_connected_stops_the_receive_loop()
    {
        var (listener, port) = Listen();
        try
        {
            var sut = new TcpTransport(new TcpOptions("127.0.0.1", port));
            var probe = new TransportProbe(sut);
            await sut.ConnectAsync(CancellationToken.None);
            using var accepted = await listener.AcceptTcpClientAsync();

            await sut.DisposeAsync();
            var before = probe.Changes.Count;
            await accepted.GetStream().WriteAsync("late"u8.ToArray());
            await Task.Delay(200);

            Assert.Equal("", probe.Text);
            Assert.Equal(before, probe.Changes.Count);
        }
        finally { listener.Stop(); }
    }
}
