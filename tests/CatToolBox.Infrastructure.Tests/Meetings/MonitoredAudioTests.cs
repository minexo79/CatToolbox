using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure.Meetings;
using NSubstitute;

namespace CatToolBox.Infrastructure.Tests.Meetings;

public sealed class MonitoredAudioTests
{
    private readonly IAudioSource _device = Substitute.For<IAudioSource>();
    private readonly MonitoredAudioSources _monitored;

    public MonitoredAudioTests()
    {
        var devices = Substitute.For<IAudioSourceFactory>();
        _device.Speaker.Returns(Speaker.Me);
        devices.Open().Returns([_device]);
        _monitored = new MonitoredAudioSources(devices, _ => "Mic");
    }

    private void Hear(params float[] samples) => _device.Samples += Raise.Event<Action<float[]>>(samples);

    [Fact]
    public void Shows_the_level_and_passes_the_audio_on()
    {
        var heard = 0;
        var source = _monitored.Open().Single();
        source.Samples += s => heard += s.Length;

        Hear(0.5f, -0.5f);

        Assert.Equal(2, heard);
        Assert.InRange(_monitored.Level(Speaker.Me), 0.85, 0.95);   // -6 dB of a 60 dB scale
        Assert.Equal(0, _monitored.Level(Speaker.Others));
        Assert.Equal("Mic", _monitored.DeviceName(Speaker.Me));
    }

    [Fact]
    public void A_muted_side_is_not_passed_on()
    {
        var heard = 0;
        var source = _monitored.Open().Single();
        source.Samples += _ => heard++;
        _monitored.SetMuted(Speaker.Me, true);

        Hear(0.5f);

        Assert.True(_monitored.IsMuted(Speaker.Me));
        Assert.Equal(0, heard);
        Assert.True(_monitored.Level(Speaker.Me) > 0);
    }

    [Fact]
    public void The_level_drops_when_the_recording_ends()
    {
        var source = _monitored.Open().Single();
        Hear(0.5f);

        source.Stop();
        source.Dispose();

        Assert.Equal(0, _monitored.Level(Speaker.Me));
        _device.Received(1).Stop();
        _device.Received(1).Dispose();
    }
}
