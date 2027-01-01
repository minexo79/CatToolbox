using System.Net;
using System.Net.Sockets;

namespace CatToolBox.Riserbot.Tests;

public sealed class LocalHttpTests
{
    [Fact]
    public void A_port_that_is_taken_meanwhile_is_replaced_by_another()
    {
        var (taken, takenPort) = LocalHttp.Start();
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var free = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var picks = new Queue<int>([takenPort, free]);

        var (listener, port) = LocalHttp.Start(picks.Dequeue);

        Assert.Equal(free, port);
        Assert.True(listener.IsListening);
        listener.Close();
        taken.Close();
    }
}
