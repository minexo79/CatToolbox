using System.Net;
using System.Net.Sockets;
using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class UdpTransportTests
{
    private static int FreePort()
    {
        using var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)u.Client.LocalEndPoint!).Port;
    }

    [Fact]
    public async Task Udp_receives_datagrams_from_any_sender_including_empty_ones()
    {
        var port = FreePort();
        await using var sut = new UdpTransport(new UdpOptions(port));
        var probe = new TransportProbe(sut);
        await sut.ConnectAsync(CancellationToken.None);
        Assert.Equal(TransportState.Connected, sut.State);

        using var sender = new UdpClient();
        await sender.SendAsync(Array.Empty<byte>(), 0, new IPEndPoint(IPAddress.Loopback, port));
        await sender.SendAsync("hello"u8.ToArray(), new IPEndPoint(IPAddress.Loopback, port));

        Assert.True(await TransportProbe.UntilAsync(() => probe.Text == "hello"));
        Assert.Equal(TransportState.Connected, sut.State);
    }

    [Fact]
    public async Task Udp_sends_to_the_remote_endpoint()
    {
        using var remote = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var remotePort = ((IPEndPoint)remote.Client.LocalEndPoint!).Port;
        await using var sut = new UdpTransport(new UdpOptions(FreePort(), "127.0.0.1", remotePort));
        await sut.ConnectAsync(CancellationToken.None);

        await sut.SendAsync("abc"u8.ToArray(), CancellationToken.None);

        var received = await remote.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("abc"u8.ToArray(), received.Buffer);
    }

    [Fact]
    public async Task Udp_bind_to_a_port_in_use_fails_with_PortInUse()
    {
        using var taken = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        var port = ((IPEndPoint)taken.Client.LocalEndPoint!).Port;
        await using var sut = new UdpTransport(new UdpOptions(port));
        var probe = new TransportProbe(sut);

        await sut.ConnectAsync(CancellationToken.None);

        Assert.Equal(TransportState.Failed, sut.State);
        Assert.Equal("Terminal.Error.PortInUse", probe.Changes.Last().ErrorKey);
    }

    [Fact]
    public async Task Udp_send_without_a_remote_address_throws_InvalidOperationException()
    {
        await using var sut = new UdpTransport(new UdpOptions(FreePort()));
        await sut.ConnectAsync(CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.SendAsync(new byte[] { 1 }, CancellationToken.None));
    }

    [Fact]
    public async Task Send_when_not_connected_throws_InvalidOperationException()
    {
        await using var sut = new UdpTransport(new UdpOptions(FreePort(), "127.0.0.1", 9));
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.SendAsync(new byte[] { 1 }, CancellationToken.None));
    }

    [Fact]
    public async Task Disposing_while_connected_stops_the_receive_loop()
    {
        var port = FreePort();
        var sut = new UdpTransport(new UdpOptions(port));
        var probe = new TransportProbe(sut);
        await sut.ConnectAsync(CancellationToken.None);
        await sut.DisposeAsync();
        var before = probe.Changes.Count;

        using var sender = new UdpClient();
        await sender.SendAsync("late"u8.ToArray(), new IPEndPoint(IPAddress.Loopback, port));
        await Task.Delay(200);

        Assert.Equal("", probe.Text);
        Assert.Equal(before, probe.Changes.Count);
    }
}
