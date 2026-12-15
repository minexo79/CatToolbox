using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class SerialTransportTests
{
    [Fact]
    public async Task Opening_a_port_that_does_not_exist_fails_with_PortUnavailable()
    {
        await using var sut = new SerialTransport(new SerialOptions("COM_DOES_NOT_EXIST"));
        var probe = new TransportProbe(sut);

        await sut.ConnectAsync(CancellationToken.None);

        Assert.Equal(TransportState.Failed, sut.State);
        Assert.Equal("Terminal.Error.PortUnavailable", probe.Changes.Last().ErrorKey);
    }

    [Fact]
    public async Task Empty_port_name_fails_without_touching_the_driver()
    {
        await using var sut = new SerialTransport(new SerialOptions(""));
        var probe = new TransportProbe(sut);

        await sut.ConnectAsync(CancellationToken.None);

        Assert.Equal(TransportState.Failed, sut.State);
        Assert.Equal("Terminal.Error.PortUnavailable", probe.Changes.Last().ErrorKey);
    }

    [Fact]
    public async Task Send_when_not_connected_throws_InvalidOperationException()
    {
        await using var sut = new SerialTransport(new SerialOptions("COM1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.SendAsync(new byte[] { 1 }, CancellationToken.None));
    }

    [Fact]
    public void Catalog_sorts_ports_naturally() =>
        Assert.Equal(new[] { "COM1", "COM2", "COM10" }, SerialPortCatalog.NaturalSort(new[] { "COM10", "COM2", "COM1" }));
}
