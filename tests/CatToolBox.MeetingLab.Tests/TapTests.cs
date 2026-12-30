using CatToolBox.Core.Meetings;
using CatToolBox.MeetingLab.Diagnostics;
using NAudio.Wave;
using NSubstitute;

namespace CatToolBox.MeetingLab.Tests;

public class TapTests
{
    private static (IAudioSourceFactory Factory, IAudioSource Source) Device(Speaker speaker = Speaker.Me)
    {
        var source = Substitute.For<IAudioSource>();
        source.Speaker.Returns(speaker);
        source.SampleRate.Returns(16000);
        var factory = Substitute.For<IAudioSourceFactory>();
        factory.Open().Returns([source]);
        return (factory, source);
    }

    [Fact]
    public void Counts_the_audio_and_lets_it_through()
    {
        var (real, device) = Device();
        var tap = new TapAudioSources(real);
        var heard = new List<float[]>();
        var source = tap.Open().Single();
        source.Samples += heard.Add;

        device.Samples += Raise.Event<Action<float[]>>(new[] { 0.5f, -0.5f, 0.5f, -0.5f });

        var channel = tap.Channels.Single();
        Assert.Equal((Speaker.Me, 4L, 1L, 0.5f, 0.5f), (channel.Speaker, channel.Samples, channel.Packets, channel.Peak, channel.Rms));
        Assert.Single(heard);
    }

    [Fact]
    public void A_muted_side_is_counted_but_not_passed_on()
    {
        var (real, device) = Device(Speaker.Others);
        var tap = new TapAudioSources(real) { MuteOthers = true };
        var heard = 0;
        tap.Open().Single().Samples += _ => heard++;

        device.Samples += Raise.Event<Action<float[]>>(new float[160]);

        Assert.Equal((0, 160L), (heard, tap.Channels.Single().Samples));
    }

    [Fact]
    public void Writes_what_it_heard_to_a_wav_file()
    {
        var (real, device) = Device();
        var folder = Directory.CreateTempSubdirectory().FullName;
        var tap = new TapAudioSources(real) { RecordTo = folder };
        var source = tap.Open().Single();

        device.Samples += Raise.Event<Action<float[]>>(new float[1600]);
        source.Dispose();

        using var wav = new WaveFileReader(Directory.GetFiles(folder, "*.wav").Single());
        Assert.Equal((16000, 1, 1600L), (wav.WaveFormat.SampleRate, wav.WaveFormat.Channels, wav.SampleCount));
    }

    [Fact]
    public async Task A_wav_file_can_stand_in_for_a_device()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "in.wav");
        using (var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(16000, 2)))
            writer.WriteSamples(Enumerable.Repeat(0.25f, 9600).ToArray(), 0, 9600);
        var (real, _) = Device();
        var tap = new TapAudioSources(real) { OthersFile = path };
        var total = 0;
        var source = tap.Open().Single();
        source.Samples += s => Interlocked.Add(ref total, s.Length);

        source.Start();
        for (var i = 0; i < 300 && total < 4800; i++)
            await Task.Delay(10);
        source.Stop();

        Assert.Equal((Speaker.Others, 16000, 4800), (source.Speaker, source.SampleRate, total));
        real.DidNotReceive().Open();
    }

    private static (TapLlms Tap, ILlmClient Inner) Llm()
    {
        var client = Substitute.For<ILlmClient>();
        var factory = Substitute.For<ILlmClientFactory>();
        factory.Create(Arg.Any<MeetingSettings>()).Returns(client);
        return (new TapLlms(factory), client);
    }

    [Fact]
    public async Task Keeps_what_was_asked_and_what_came_back()
    {
        var (tap, client) = Llm();
        client.CompleteAsync("mine", "lines", Arg.Any<CancellationToken>()).Returns("<think>x</think>reply");
        tap.SystemOverride = "mine";

        await tap.Create(new MeetingSettings())!.CompleteAsync("theirs", "lines", default);

        var call = tap.Calls.Single();
        Assert.Equal(("mine", "lines", "<think>x</think>reply", ""), (call.System, call.User, call.Reply, call.Error));
    }

    [Fact]
    public async Task A_slow_service_times_out_and_says_so()
    {
        var (tap, client) = Llm();
        client.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(async c => { await Task.Delay(5000, c.Arg<CancellationToken>()); return ""; });
        tap.Timeout = TimeSpan.FromMilliseconds(50);

        var error = await Assert.ThrowsAsync<LlmException>(() => tap.Create(new MeetingSettings())!.CompleteAsync("s", "u", default));

        Assert.Equal(("timeout", "timeout"), (error.Message, tap.Calls.Single().Error));
    }
}
