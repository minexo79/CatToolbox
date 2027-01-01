using System.Diagnostics;
using CatToolBox.Core.Meetings;

namespace CatToolBox.MeetingLab.Diagnostics;

/// <summary>What one recognition stream has done. Streams are made in the order the audio sources open.</summary>
public sealed class StreamStats(int number, int sampleRate)
{
    public int Number { get; } = number;
    public int SampleRate { get; } = sampleRate;
    public double AudioSeconds { get; internal set; }
    public TimeSpan Busy { get; internal set; }
    public double LongestMs { get; internal set; }
    public long Calls { get; internal set; }
    public int Sentences { get; internal set; }
    public string LastText { get; internal set; } = "";

    /// <summary>Time spent for each second of audio; under 1 keeps up.</summary>
    public double RealTimeFactor => AudioSeconds > 0 ? Busy.TotalSeconds / AudioSeconds : 0;
}

public sealed class TapRecognizers(ISpeechRecognizerFactory inner) : ISpeechRecognizerFactory
{
    private readonly List<StreamStats> _streams = [];

    public TimeSpan LoadTime { get; private set; }
    public IReadOnlyList<StreamStats> Streams { get { lock (_streams) return [.. _streams]; } }

    public ISpeechRecognizer Create(string modelDirectory)
    {
        var watch = Stopwatch.StartNew();
        var recognizer = inner.Create(modelDirectory);
        LoadTime = watch.Elapsed;
        lock (_streams)
            _streams.Clear();
        return new Recognizer(this, recognizer);
    }

    private sealed class Recognizer(TapRecognizers owner, ISpeechRecognizer recognizer) : ISpeechRecognizer
    {
        public ISpeechStream CreateStream(int sampleRate)
        {
            var stream = recognizer.CreateStream(sampleRate);
            lock (owner._streams)
            {
                var stats = new StreamStats(owner._streams.Count + 1, sampleRate);
                owner._streams.Add(stats);
                return new Stream(stream, stats);
            }
        }

        public void Dispose() => recognizer.Dispose();
    }

    private sealed class Stream(ISpeechStream stream, StreamStats stats) : ISpeechStream
    {
        public SpeechResult Accept(float[] samples)
        {
            var watch = Stopwatch.StartNew();
            var result = stream.Accept(samples);
            var took = watch.Elapsed;
            stats.Busy += took;
            stats.LongestMs = Math.Max(stats.LongestMs, took.TotalMilliseconds);
            stats.AudioSeconds += (double)samples.Length / stats.SampleRate;
            stats.Calls++;
            if (result.Text.Length > 0)
                stats.LastText = result.Text;
            if (result.Final && result.Text.Length > 0)
                stats.Sentences++;
            return result;
        }

        public string Finish() => stream.Finish();
        public void Dispose() => stream.Dispose();
    }
}
