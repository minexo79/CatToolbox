using CatToolBox.Core.Meetings;

namespace CatToolBox.Core.Tests.Meetings;

/// <summary>A microphone the test speaks into: each utterance is a marked chunk the fake stream turns back into text.</summary>
internal sealed class FakeSource(Speaker speaker, int sampleRate) : IAudioSource
{
    public Speaker Speaker => speaker;
    public int SampleRate => sampleRate;
    public event Action<float[]>? Samples;
    public event Action<string>? Failed;
    public event Action? DefaultChanged;
    public void SwitchDefault() => DefaultChanged?.Invoke();
    public bool Started, Stopped, Disposed, RefuseToStart;
    public FakeStream Stream { get; } = new();

    public void Start()
    {
        if (RefuseToStart)
            throw new InvalidOperationException("no device");
        Started = true;
    }

    public void Stop() => Stopped = true;
    public void Dispose() => Disposed = true;
    public void Fail() => Failed?.Invoke("gone");

    public void Say(string text, bool final = true)
    {
        lock (Stream.Script)
            Stream.Script.Enqueue(new SpeechResult(text, final));
        var chunk = new float[sampleRate / 10];
        chunk[0] = 1;
        Samples?.Invoke(chunk);
    }
}

internal sealed class FakeStream : ISpeechStream
{
    public Queue<SpeechResult> Script { get; } = new();
    public string Tail = "";
    public int LargestChunk;

    public SpeechResult Accept(float[] samples)
    {
        LargestChunk = Math.Max(LargestChunk, samples.Length);
        lock (Script)
            return samples.Length > 0 && samples[0] == 1 && Script.Count > 0 ? Script.Dequeue() : new SpeechResult("", false);
    }

    public string Finish() => Tail;
    public void Dispose() { }
}

internal sealed class FakeRecognizers(IReadOnlyList<FakeSource> sources) : ISpeechRecognizerFactory, IAudioSourceFactory, ISpeechRecognizer
{
    public bool Broken, Disposed;

    public ISpeechRecognizer Create(string modelDirectory) => Broken ? throw new InvalidOperationException("bad model") : this;
    public ISpeechStream CreateStream(int sampleRate) => sources.Single(s => s.SampleRate == sampleRate).Stream;
    public IReadOnlyList<IAudioSource> Open() => [.. sources];
    public void Dispose() => Disposed = true;
}
