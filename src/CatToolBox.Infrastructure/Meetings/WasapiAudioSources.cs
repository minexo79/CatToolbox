using System.Runtime.InteropServices;
using CatToolBox.Core.Meetings;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace CatToolBox.Infrastructure.Meetings;

/// <summary>The default microphone ("me") and what the computer plays ("others").</summary>
public sealed class WasapiAudioSourceFactory(ILogger<WasapiAudioSourceFactory> logger) : IAudioSourceFactory
{
    public IReadOnlyList<IAudioSource> Open()
    {
        var sources = new List<IAudioSource>();
        Add(sources, Speaker.Me, () => new WasapiCapture());
        Add(sources, Speaker.Others, () => new WasapiLoopbackCapture());
        return sources;
    }

    private void Add(List<IAudioSource> sources, Speaker speaker, Func<IWaveIn> create)
    {
        try
        {
            sources.Add(new Source(speaker, create()));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            logger.LogWarning("No {Speaker} audio device: {Error}", speaker, ex.GetType().Name);
        }
    }

    private sealed class Source : IAudioSource
    {
        private readonly IWaveIn _capture;
        private readonly BufferedWaveProvider _buffer;
        private readonly ISampleProvider _samples;

        public Source(Speaker speaker, IWaveIn capture)
        {
            Speaker = speaker;
            _capture = capture;
            _buffer = new BufferedWaveProvider(capture.WaveFormat) { ReadFully = false, DiscardOnBufferOverflow = true };
            _samples = _buffer.ToSampleProvider();
            capture.DataAvailable += OnData;
            capture.RecordingStopped += OnStopped;
        }

        public Speaker Speaker { get; }
        public int SampleRate => _capture.WaveFormat.SampleRate;
        public event Action<float[]>? Samples;
        public event Action<string>? Failed;

        public void Start() => _capture.StartRecording();
        public void Stop() => _capture.StopRecording();

        public void Dispose()
        {
            _capture.DataAvailable -= OnData;
            _capture.RecordingStopped -= OnStopped;
            _capture.Dispose();
        }

        private void OnData(object? sender, WaveInEventArgs e)
        {
            var format = _capture.WaveFormat;
            _buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            var chunk = new float[e.BytesRecorded / (format.BitsPerSample / 8)];
            var read = _samples.Read(chunk, 0, chunk.Length);
            if (read > 0)
                Samples?.Invoke(AudioMath.ToMono(chunk.AsSpan(0, read), format.Channels));
        }

        private void OnStopped(object? sender, StoppedEventArgs e)
        {
            if (e.Exception is not null)
                Failed?.Invoke(e.Exception.GetType().Name);
        }
    }
}
