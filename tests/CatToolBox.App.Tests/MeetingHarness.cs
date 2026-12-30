using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Tests;

/// <summary>A real <see cref="MeetingSession"/> over fake devices, model and LLM.</summary>
internal sealed class MeetingHarness : IDisposable
{
    public readonly string Folder = Directory.CreateTempSubdirectory().FullName;
    public readonly FakeTimeProvider Clock = new(new DateTimeOffset(2026, 12, 30, 13, 18, 0, TimeSpan.Zero));
    public readonly ISettingsService Settings = Substitute.For<ISettingsService>();
    public readonly ISecretStore Secrets = Substitute.For<ISecretStore>();
    public readonly ISpeechModelStore Models = Substitute.For<ISpeechModelStore>();
    public readonly ILlmClientFactory Llms = Substitute.For<ILlmClientFactory>();
    public readonly ILlmClient Llm = Substitute.For<ILlmClient>();
    public readonly IAudioSource Microphone = Substitute.For<IAudioSource>();
    public readonly IAppPaths Paths = Substitute.For<IAppPaths>();
    public readonly MeetingSession Session;
    private AppSettings _current = new();
    private readonly Queue<SpeechResult> _heard = new();

    /// <summary>The microphone hears one sentence.</summary>
    public void Say(string text, bool final = true)
    {
        lock (_heard)
            _heard.Enqueue(new SpeechResult(text, final));
        Microphone.Samples += Raise.Event<Action<float[]>>(new float[1600]);
    }

    public MeetingHarness()
    {
        Settings.Current.Returns(_ => _current);
        Settings.When(s => s.Update(Arg.Any<AppSettings>())).Do(c => _current = c.Arg<AppSettings>().Normalize());
        var secrets = new Dictionary<string, string>();
        Secrets.Get(Arg.Any<string>()).Returns(c => secrets.GetValueOrDefault(c.Arg<string>(), ""));
        Secrets.When(s => s.Set(Arg.Any<string>(), Arg.Any<string>())).Do(c => secrets[c.ArgAt<string>(0)] = c.ArgAt<string>(1));
        Models.State.Returns(ModelState.Ready);
        Models.Directory.Returns(Folder);
        Models.DownloadBytes.Returns(133895136);
        Paths.MeetingsDirectory.Returns(Folder);
        Paths.ModelsDirectory.Returns(Folder);
        Microphone.SampleRate.Returns(16000);
        var audio = Substitute.For<IAudioSourceFactory>();
        audio.Open().Returns([Microphone]);
        var stream = Substitute.For<ISpeechStream>();
        stream.Accept(Arg.Any<float[]>()).Returns(_ =>
        {
            lock (_heard)
                return _heard.Count > 0 ? _heard.Dequeue() : new SpeechResult("", false);
        });
        stream.Finish().Returns("");
        var recognizer = Substitute.For<ISpeechRecognizer>();
        recognizer.CreateStream(Arg.Any<int>()).Returns(stream);
        var recognizers = Substitute.For<ISpeechRecognizerFactory>();
        recognizers.Create(Arg.Any<string>()).Returns(recognizer);
        Session = new MeetingSession(Models, recognizers, audio, Llms, Settings, Paths, Clock, NullLogger<MeetingSession>.Instance);
    }

    public static MeetingLabels Labels { get; } = new("會議紀錄", "開始時間", "長度", "總結", "逐字稿", "我", "其他人", "未涵蓋 {0}");

    public Task<StartResult> StartAsync() => Session.StartAsync("週會", Labels, "繁體中文");

    public void Dispose() => Directory.Delete(Folder, true);
}
