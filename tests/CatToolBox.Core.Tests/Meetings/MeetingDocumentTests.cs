using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;

namespace CatToolBox.Core.Tests.Meetings;

public sealed class MeetingDocumentTests
{
    internal static readonly MeetingLabels Labels = new("會議紀錄", "開始時間", "長度", "摘要", "逐字稿", "我", "其他人", "摘要未涵蓋此時間之後");
    private static readonly DateTime At = new(2026, 12, 30, 13, 18, 0);

    [Fact]
    public void FileName_strips_characters_windows_refuses() =>
        Assert.Equal("2026-12-30 1318 a b c.md", MeetingDocument.FileName(At, "a/b:c?. "));

    [Fact]
    public void FileName_without_a_title() => Assert.Equal("2026-12-30 1318.md", MeetingDocument.FileName(At, "  "));

    [Fact]
    public void FileName_limits_the_title_to_80_characters() =>
        Assert.Equal($"2026-12-30 1318 {new string('x', 80)}.md", MeetingDocument.FileName(At, new string('x', 200)));

    [Fact]
    public void UniquePath_never_returns_an_existing_file()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            Assert.Equal(Path.Combine(dir, "x.md"), MeetingDocument.UniquePath(dir, "x.md"));
            File.WriteAllText(Path.Combine(dir, "x.md"), "");
            Assert.Equal(Path.Combine(dir, "x (2).md"), MeetingDocument.UniquePath(dir, "x.md"));
            File.WriteAllText(Path.Combine(dir, "x (2).md"), "");
            Assert.Equal(Path.Combine(dir, "x (3).md"), MeetingDocument.UniquePath(dir, "x.md"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Line_shows_time_speaker_and_text() =>
        Assert.Equal("- `00:00:04` **我**：哈囉", MeetingDocument.Line(new(TimeSpan.FromSeconds(4.7), Speaker.Me, "哈囉"), Labels));

    [Fact]
    public void Render_orders_lines_by_time_and_marks_the_uncovered_part()
    {
        var md = MeetingDocument.Render("週會", At, TimeSpan.FromMinutes(12), "## 重點", TimeSpan.FromMinutes(5),
            [new(TimeSpan.FromSeconds(9), Speaker.Others, "後面"), new(TimeSpan.FromSeconds(4), Speaker.Me, "前面")], Labels);

        Assert.StartsWith("# 會議紀錄：週會", md);
        Assert.Contains("開始時間：2026-12-30 13:18", md);
        Assert.Contains("長度：00:12:00", md);
        Assert.Contains("摘要未涵蓋此時間之後 00:05:00", md);
        Assert.True(md.IndexOf("前面", StringComparison.Ordinal) < md.IndexOf("後面", StringComparison.Ordinal));
        Assert.True(md.IndexOf("## 重點", StringComparison.Ordinal) < md.IndexOf("前面", StringComparison.Ordinal));
    }

    [Fact]
    public void Normalize_clamps_interval_and_unknown_provider()
    {
        Assert.Equal(1, new MeetingSettings { IntervalMinutes = 0 }.Normalize().IntervalMinutes);
        Assert.Equal(30, new MeetingSettings { IntervalMinutes = 99 }.Normalize().IntervalMinutes);
        Assert.Equal(LlmProvider.None, new MeetingSettings { Provider = (LlmProvider)99 }.Normalize().Provider);
        Assert.Empty(new MeetingSettings { Models = null! }.Normalize().Models);
        Assert.Equal(3, new AppSettings().Normalize().Meeting.IntervalMinutes);
        Assert.NotNull((new AppSettings { Meeting = null! }).Normalize().Meeting);
    }

    [Fact]
    public void Presets_cover_every_provider_and_local_ones_need_no_key()
    {
        Assert.Equal(Enum.GetValues<LlmProvider>().Where(p => p != LlmProvider.None), LlmPresets.All.Select(p => p.Provider));
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai", LlmPresets.Get(LlmProvider.Gemini).BaseUrl);
        Assert.Equal("http://localhost:11434/v1", LlmPresets.Get(LlmProvider.Ollama).BaseUrl);
        Assert.False(LlmPresets.Get(LlmProvider.Ollama).NeedsKey);
        Assert.False(LlmPresets.Get(LlmProvider.Custom).NeedsKey);
        Assert.True(LlmPresets.Get(LlmProvider.Claude).NeedsKey);
    }
}
