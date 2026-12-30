using System.Reflection;
using System.Runtime.InteropServices;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;
using SherpaOnnx;

namespace CatToolBox.Infrastructure.Meetings;

/// <summary>The knobs of the recognizer. Silences are in seconds.</summary>
/// <param name="Threads">One is several times faster than real time; a second one spins while it waits for audio and
/// costs about three cores (measured: 2.74 cores against 0.17 for two live streams).</param>
/// <param name="SilenceBeforeSpeech">Silence that ends a sentence in which nothing was recognised yet.</param>
/// <param name="SilenceAfterSpeech">Silence that ends a sentence with words in it.</param>
public sealed record RecognizerOptions(int Threads = 1, float SilenceBeforeSpeech = 2.4f, float SilenceAfterSpeech = 0.8f,
    float LongestSentence = 20f);

/// <summary>Streaming Chinese/English recognition with sherpa-onnx. Used from one thread at a time.</summary>
public sealed class SherpaRecognizerFactory(ISettingsService settings) : ISpeechRecognizerFactory
{
    /// <summary>Used by the next recognizer that is created.</summary>
    public RecognizerOptions Options { get; set; } = new();

    public ISpeechRecognizer Create(string modelDirectory)
    {
        var config = new OnlineRecognizerConfig();
        config.FeatConfig.SampleRate = 16000;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.Transducer.Encoder = "encoder.int8.onnx";
        config.ModelConfig.Transducer.Decoder = "decoder.onnx";
        config.ModelConfig.Transducer.Joiner = "joiner.int8.onnx";
        config.ModelConfig.Tokens = "tokens.txt";
        config.ModelConfig.NumThreads = Options.Threads;
        config.DecodingMethod = "greedy_search";
        config.EnableEndpoint = 1;
        config.Rule1MinTrailingSilence = Options.SilenceBeforeSpeech;
        config.Rule2MinTrailingSilence = Options.SilenceAfterSpeech;
        config.Rule3MinUtteranceLength = Options.LongestSentence;
        return new Recognizer(Load(config, modelDirectory), settings.Current.Language == AppLanguages.TraditionalChinese);
    }

    private static readonly Lock Loading = new();

    // sherpa-onnx takes file names in the ANSI code page but reads them as UTF-8, so a folder with Chinese in its
    // name cannot be passed. The names above are relative to the model folder instead, which is current while loading.
    private static OnlineRecognizer Load(OnlineRecognizerConfig config, string modelDirectory)
    {
        string[] files = [config.ModelConfig.Transducer.Encoder, config.ModelConfig.Transducer.Decoder,
            config.ModelConfig.Transducer.Joiner, config.ModelConfig.Tokens];
        if (!files.All(name => new FileInfo(Path.Combine(modelDirectory, name)) is { Exists: true, Length: > 0 }))
            throw new InvalidDataException("The speech model is incomplete.");

        lock (Loading)
        {
            var before = Environment.CurrentDirectory;
            try
            {
                Environment.CurrentDirectory = modelDirectory;
                var recognizer = new OnlineRecognizer(config);
                // A failed load returns a recognizer without a native object, and using it ends the process.
                if (typeof(OnlineRecognizer).GetField("_handle", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(recognizer)
                    is HandleRef { Handle: 0 })
                    throw new InvalidDataException("The speech model could not be loaded.");
                return recognizer;
            }
            finally
            {
                Environment.CurrentDirectory = before;
            }
        }
    }

    private sealed class Recognizer(OnlineRecognizer recognizer, bool traditional) : ISpeechRecognizer
    {
        public ISpeechStream CreateStream(int sampleRate) => new Stream(recognizer, recognizer.CreateStream(), sampleRate, traditional);
        public void Dispose() => recognizer.Dispose();
    }

    private sealed class Stream(OnlineRecognizer recognizer, OnlineStream stream, int sampleRate, bool traditional) : ISpeechStream
    {
        // The native side resamples to the model's rate.
        public SpeechResult Accept(float[] samples)
        {
            stream.AcceptWaveform(sampleRate, samples);
            Decode();
            var text = Text();
            if (!recognizer.IsEndpoint(stream))
                return new(text, false);
            recognizer.Reset(stream);
            return new(text, true);
        }

        public string Finish()
        {
            stream.AcceptWaveform(sampleRate, new float[(int)(sampleRate * 0.6)]);
            stream.InputFinished();
            Decode();
            return Text();
        }

        public void Dispose() => stream.Dispose();

        private void Decode()
        {
            while (recognizer.IsReady(stream))
                recognizer.Decode(stream);
        }

        private string Text()
        {
            var text = recognizer.GetResult(stream).Text.Trim();
            return traditional ? ChineseText.ToTraditional(text) : text;
        }
    }
}
