using System.IO;
using CatToolBox.Core.Meetings;
using NAudio.Wave;

namespace CatToolBox.MeetingLab.Diagnostics;

/// <summary>What one side of the meeting has delivered so far.</summary>
public sealed class AudioChannel(Speaker speaker, int sampleRate, string origin)
{
    public Speaker Speaker { get; } = speaker;
    public int SampleRate { get; } = sampleRate;
    public string Origin { get; } = origin;
    public long Samples { get; internal set; }
    public long Packets { get; internal set; }
    public float Peak { get; internal set; }
    public float Rms { get; internal set; }
    public DateTime? LastPacket { get; internal set; }
    public string State { get; internal set; } = "開啟";
}

/// <summary>Sits between the session and the devices: counts, mutes, records, or replaces a device by a WAV file.</summary>
public sealed class TapAudioSources(IAudioSourceFactory devices) : IAudioSourceFactory
{
    public bool MuteMe { get; set; }
    public bool MuteOthers { get; set; }

    /// <summary>A folder for WAV copies of what each side delivers; empty records nothing.</summary>
    public string RecordTo { get; set; } = "";

    /// <summary>With either file set, no device is opened.</summary>
    public string MeFile { get; set; } = "";
    public string OthersFile { get; set; } = "";

    public IReadOnlyList<AudioChannel> Channels { get; private set; } = [];

    public IReadOnlyList<IAudioSource> Open()
    {
        var inner = new List<(IAudioSource Source, string Origin)>();
        if (MeFile.Length > 0)
            inner.Add((new WavSource(Speaker.Me, MeFile), Path.GetFileName(MeFile)));
        if (OthersFile.Length > 0)
            inner.Add((new WavSource(Speaker.Others, OthersFile), Path.GetFileName(OthersFile)));
        if (inner.Count == 0)
            inner.AddRange(devices.Open().Select(s => (s, "音訊裝置")));

        var taps = inner.Select(s => new Tap(this, s.Source, s.Origin)).ToList();
        Channels = [.. taps.Select(t => t.Channel)];
        return taps;
    }

    private sealed class Tap : IAudioSource
    {
        private readonly TapAudioSources _owner;
        private readonly IAudioSource _inner;
        private readonly Lock _writing = new();
        private WaveFileWriter? _wav;

        public Tap(TapAudioSources owner, IAudioSource inner, string origin)
        {
            (_owner, _inner) = (owner, inner);
            Channel = new AudioChannel(inner.Speaker, inner.SampleRate, origin);
            if (owner.RecordTo.Length > 0)
            {
                Directory.CreateDirectory(owner.RecordTo);
                _wav = new WaveFileWriter(Path.Combine(owner.RecordTo, $"{DateTime.Now:yyyyMMdd-HHmmss}-{inner.Speaker}.wav"),
                    WaveFormat.CreateIeeeFloatWaveFormat(inner.SampleRate, 1));
            }

            inner.Samples += OnSamples;
            inner.Failed += error =>
            {
                Channel.State = "中斷：" + error;
                Failed?.Invoke(error);
            };
            inner.DefaultChanged += () =>
            {
                Channel.State = "預設裝置已改變";
                DefaultChanged?.Invoke();
            };
        }

        public AudioChannel Channel { get; }
        public Speaker Speaker => _inner.Speaker;
        public int SampleRate => _inner.SampleRate;
        public event Action<float[]>? Samples;
        public event Action<string>? Failed;
        public event Action? DefaultChanged;

        private void OnSamples(float[] samples)
        {
            float peak = 0;
            double squares = 0;
            foreach (var s in samples)
            {
                peak = Math.Max(peak, Math.Abs(s));
                squares += s * s;
            }

            Channel.Samples += samples.Length;
            Channel.Packets++;
            Channel.Peak = peak;
            Channel.Rms = samples.Length == 0 ? 0 : (float)Math.Sqrt(squares / samples.Length);
            Channel.LastPacket = DateTime.Now;
            lock (_writing)
                _wav?.WriteSamples(samples, 0, samples.Length);
            if (!(Speaker == Speaker.Me ? _owner.MuteMe : _owner.MuteOthers))
                Samples?.Invoke(samples);
        }

        public void Start()
        {
            _inner.Start();
            Channel.State = "錄音中";
        }

        public void Stop()
        {
            _inner.Stop();
            Channel.State = "已停止";
        }

        public void Dispose()
        {
            _inner.Samples -= OnSamples;
            _inner.Dispose();
            lock (_writing)
            {
                _wav?.Dispose();
                _wav = null;
            }
        }
    }

    /// <summary>Plays a WAV file into the session at the speed it was recorded.</summary>
    private sealed class WavSource : IAudioSource
    {
        private readonly WaveFileReader _reader;
        private readonly ISampleProvider _samples;
        private readonly CancellationTokenSource _stop = new();

        public WavSource(Speaker speaker, string path)
        {
            Speaker = speaker;
            _reader = new WaveFileReader(path);
            _samples = _reader.ToSampleProvider();
        }

        public Speaker Speaker { get; }
        public int SampleRate => _reader.WaveFormat.SampleRate;
        public event Action<float[]>? Samples;
        public event Action<string>? Failed;
        public event Action? DefaultChanged { add { } remove { } }

        public void Start() => _ = PlayAsync(_stop.Token);
        public void Stop() => _stop.Cancel();

        private async Task PlayAsync(CancellationToken ct)
        {
            try
            {
                var channels = _reader.WaveFormat.Channels;
                var buffer = new float[SampleRate / 10 * channels];
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
                while (await timer.WaitForNextTickAsync(ct))
                {
                    var read = _samples.Read(buffer, 0, buffer.Length);
                    if (read == 0)
                        return;
                    var mono = new float[read / channels];
                    for (var i = 0; i < mono.Length; i++)
                    {
                        for (var c = 0; c < channels; c++)
                            mono[i] += buffer[i * channels + c] / channels;
                    }

                    Samples?.Invoke(mono);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Failed?.Invoke(ex.GetType().Name);
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _reader.Dispose();
        }
    }
}
