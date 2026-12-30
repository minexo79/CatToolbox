using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Diagnostics;

/// <summary>Stands in for the model, the devices and the recognizer during a smoke run: no download, no recording.</summary>
public sealed class FakeMeeting : ISpeechModelStore, IAudioSourceFactory, ISpeechRecognizerFactory, ISpeechRecognizer, ISpeechStream, IAudioSource
{
    public const string Sentence = "smoke 會議的一句話";
    private const float Spoken = 1;
    private bool _pending;

    public ModelState State => ModelState.Ready;
    public double Progress => 1;
    public string Directory => "smoke-model";
    public long DownloadBytes => 0;
    public event EventHandler? Changed { add { } remove { } }
    public Task DownloadAsync(CancellationToken ct = default) => Task.CompletedTask;
    public void Cancel() { }
    public void Delete() { }

    public IReadOnlyList<IAudioSource> Open() => [this];
    public Speaker Speaker => Speaker.Me;
    public int SampleRate => 16000;
    public event Action<float[]>? Samples;
    public event Action<string>? Failed { add { } remove { } }
    public event Action? DefaultChanged { add { } remove { } }
    public void Start() => _pending = false;
    public void Stop() { }

    /// <summary>The microphone hears <see cref="Sentence"/>.</summary>
    public void Say()
    {
        _pending = true;
        var chunk = new float[1600];
        chunk[0] = Spoken;
        Samples?.Invoke(chunk);
    }

    public ISpeechRecognizer Create(string modelDirectory) => this;
    public ISpeechStream CreateStream(int sampleRate) => this;

    public SpeechResult Accept(float[] samples)
    {
        if (!_pending || samples.Length == 0 || samples[0] != Spoken)
            return new SpeechResult("", false);
        _pending = false;
        return new SpeechResult(Sentence, true);
    }

    public string Finish() => "";
    public void Dispose() { }
}
