using CatToolBox.Core.Meetings;
using NAudio.CoreAudioApi;

namespace CatToolBox.Infrastructure.Meetings;

/// <summary>The audio devices with a level meter and a mute switch for each side.</summary>
/// <param name="deviceName">Null for the names of the Windows default devices.</param>
public sealed class MonitoredAudioSources(IAudioSourceFactory devices, Func<Speaker, string?>? deviceName = null)
    : IAudioSourceFactory, IAudioMonitor
{
    private readonly double[] _levels = new double[2];
    private readonly bool[] _muted = new bool[2];

    public IReadOnlyList<IAudioSource> Open() => [.. devices.Open().Select(source => new Metered(this, source))];

    public string? DeviceName(Speaker speaker) => deviceName is null ? DefaultDevice(speaker) : deviceName(speaker);
    public double Level(Speaker speaker) => _levels[(int)speaker];
    public bool IsMuted(Speaker speaker) => _muted[(int)speaker];
    public void SetMuted(Speaker speaker, bool muted) => _muted[(int)speaker] = muted;

    private static string? DefaultDevice(Speaker speaker)
    {
        var (flow, role) = speaker == Speaker.Me ? (DataFlow.Capture, Role.Console) : (DataFlow.Render, Role.Multimedia);
        try
        {
            using var all = new MMDeviceEnumerator();
            if (!all.HasDefaultAudioEndpoint(flow, role))
                return null;
            using var device = all.GetDefaultAudioEndpoint(flow, role);
            return device.FriendlyName;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private sealed class Metered : IAudioSource
    {
        private readonly MonitoredAudioSources _owner;
        private readonly IAudioSource _inner;

        public Metered(MonitoredAudioSources owner, IAudioSource inner)
        {
            (_owner, _inner) = (owner, inner);
            inner.Samples += OnSamples;
            inner.Failed += error => Failed?.Invoke(error);
            inner.DefaultChanged += () => DefaultChanged?.Invoke();
        }

        public Speaker Speaker => _inner.Speaker;
        public int SampleRate => _inner.SampleRate;
        public event Action<float[]>? Samples;
        public event Action<string>? Failed;
        public event Action? DefaultChanged;

        private void OnSamples(float[] samples)
        {
            double squares = 0;
            foreach (var s in samples)
                squares += s * s;
            var rms = samples.Length == 0 ? 0 : Math.Sqrt(squares / samples.Length);
            // -60 dB..0 dB.
            _owner._levels[(int)Speaker] = Math.Clamp((20 * Math.Log10(Math.Max(rms, 1e-6)) + 60) / 60, 0, 1);
            if (!_owner._muted[(int)Speaker])
                Samples?.Invoke(samples);
        }

        public void Start() => _inner.Start();

        public void Stop()
        {
            _inner.Stop();
            _owner._levels[(int)Speaker] = 0;
        }

        public void Dispose()
        {
            _inner.Samples -= OnSamples;
            _owner._levels[(int)Speaker] = 0;
            _inner.Dispose();
        }
    }
}
