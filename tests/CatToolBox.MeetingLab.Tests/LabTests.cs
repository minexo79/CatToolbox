using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure;
using CatToolBox.MeetingLab.Diagnostics;
using NSubstitute;

namespace CatToolBox.MeetingLab.Tests;

public class LabTests
{
    [Fact]
    public void Times_the_recognizer()
    {
        var stream = Substitute.For<ISpeechStream>();
        stream.Accept(Arg.Any<float[]>()).Returns(new SpeechResult("一", false), new SpeechResult("一句", true));
        var recognizer = Substitute.For<ISpeechRecognizer>();
        recognizer.CreateStream(16000).Returns(stream);
        var inner = Substitute.For<ISpeechRecognizerFactory>();
        inner.Create("m").Returns(recognizer);
        var tap = new TapRecognizers(inner);

        var timed = tap.Create("m").CreateStream(16000);
        timed.Accept(new float[8000]);
        timed.Accept(new float[8000]);

        var stats = tap.Streams.Single();
        Assert.Equal((1.0, 2L, 1, "一句"), (stats.AudioSeconds, stats.Calls, stats.Sentences, stats.LastText));
        Assert.True(stats.Busy > TimeSpan.Zero);
    }

    [Fact]
    public void Shares_the_model_but_keeps_its_own_files()
    {
        var main = new AppPaths(Directory.CreateTempSubdirectory().FullName);
        var lab = new LabPaths(main);

        Assert.Equal(main.ModelsDirectory, lab.ModelsDirectory);
        Assert.Equal(Path.Combine(main.Root, "meeting-lab", "meetings"), lab.MeetingsDirectory);
        Assert.Equal(Path.Combine(main.Root, "meeting-lab", "settings.json"), lab.SettingsPath);
    }

    [Fact]
    public void Takes_over_the_meeting_settings_and_keys_once()
    {
        var main = new AppPaths(Directory.CreateTempSubdirectory().FullName);
        Directory.CreateDirectory(main.SecretsDirectory);
        File.WriteAllText(main.SettingsPath, """{ "Language": "en", "meeting": { "Provider": 2, "Models": { "Groq": "m" } } }""");
        File.WriteAllText(Path.Combine(main.SecretsDirectory, "llm-groq"), "cipher");
        File.WriteAllText(Path.Combine(main.SecretsDirectory, "apify-token"), "other");
        var lab = new LabPaths(main);

        var seed = lab.Seed();

        Assert.Equal(("en", LlmProvider.Groq, "m"), (seed!.Language, seed.Meeting.Provider, seed.Meeting.Models[LlmProvider.Groq]));
        Assert.Equal(["llm-groq"], Directory.GetFiles(lab.SecretsDirectory).Select(Path.GetFileName));

        File.WriteAllText(lab.SettingsPath, "{}");
        Assert.Null(lab.Seed());
    }
}
