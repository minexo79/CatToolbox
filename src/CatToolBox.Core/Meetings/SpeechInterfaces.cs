namespace CatToolBox.Core.Meetings;

public interface IAudioSource : IDisposable
{
    Speaker Speaker { get; }
    int SampleRate { get; }

    /// <summary>Mono audio, on the capture thread.</summary>
    event Action<float[]>? Samples;

    /// <summary>The device went away while recording.</summary>
    event Action<string>? Failed;

    /// <summary>Windows now uses another device by default; this one is still being recorded.</summary>
    event Action? DefaultChanged;

    void Start();
    void Stop();
}

public interface IAudioSourceFactory
{
    /// <summary>The devices that could be opened; possibly none.</summary>
    IReadOnlyList<IAudioSource> Open();
}

/// <param name="Text">The sentence so far.</param>
/// <param name="Final">True when the sentence is finished; the next audio starts a new one.</param>
public sealed record SpeechResult(string Text, bool Final);

public interface ISpeechStream : IDisposable
{
    SpeechResult Accept(float[] samples);

    /// <summary>Whatever is left of the last sentence.</summary>
    string Finish();
}

public interface ISpeechRecognizer : IDisposable
{
    ISpeechStream CreateStream(int sampleRate);
}

public interface ISpeechRecognizerFactory
{
    ISpeechRecognizer Create(string modelDirectory);
}
