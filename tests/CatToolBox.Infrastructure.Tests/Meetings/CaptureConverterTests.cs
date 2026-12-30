using CatToolBox.Infrastructure.Meetings;
using NAudio.Wave;

namespace CatToolBox.Infrastructure.Tests.Meetings;

public class CaptureConverterTests
{
    [Fact]
    public void The_empty_packet_loopback_starts_with_is_harmless()
    {
        var sut = new CaptureConverter(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2));

        Assert.Empty(sut.ToMono(new byte[38400], 0));

        var packet = new byte[16];
        Buffer.BlockCopy(new[] { 0.2f, 0.4f, -0.5f, -0.5f }, 0, packet, 0, packet.Length);
        Assert.Equal([0.3f, -0.5f], sut.ToMono(packet, packet.Length), (a, b) => Math.Abs(a - b) < 1e-6f);
    }
}
