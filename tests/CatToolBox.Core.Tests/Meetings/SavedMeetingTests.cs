using CatToolBox.Core.Meetings;

namespace CatToolBox.Core.Tests.Meetings;

public class SavedMeetingTests
{
    private static readonly MeetingLabels Labels = new("會議紀錄", "開始", "長度", "摘要", "逐字稿", "我", "其他人", "未涵蓋");

    [Fact]
    public void Reading_a_file_for_the_list_gives_the_same_as_reading_all_of_it()
    {
        var path = Path.GetTempFileName();
        try
        {
            var lines = Enumerable.Range(0, 3).Select(i => new TranscriptLine(TimeSpan.FromSeconds(i), Speaker.Me, $"## not a heading {i}")).ToList();
            var finished = MeetingDocument.Render("週會", new DateTime(2026, 12, 30, 9, 0, 0), TimeSpan.FromMinutes(5),
                "## 重點\n- 出貨", TimeSpan.FromMinutes(4), lines, Labels);
            var unfinished = MeetingDocument.Header("週會", new DateTime(2026, 12, 30, 9, 0, 0), Labels) + "\n" + MeetingDocument.Line(lines[0], Labels) + "\n";
            foreach (var text in new[] { finished, unfinished, "# 會議紀錄\n" })
            {
                File.WriteAllText(path, text);
                Assert.Equal(SavedMeeting.Read(text), SavedMeeting.ReadFile(path));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
    private static readonly IReadOnlyList<TranscriptLine> Spoken =
        [new(TimeSpan.FromSeconds(4), Speaker.Me, "第一句"), new(TimeSpan.FromMinutes(61), Speaker.Others, "第二句")];

    private static string Finished(string summary) => MeetingDocument.Render("週會", new DateTime(2026, 12, 30, 14, 0, 0),
        TimeSpan.FromMinutes(62), summary, TimeSpan.FromSeconds(4), Spoken, Labels);

    [Fact]
    public void Reads_the_transcript_back() => Assert.Equal(Spoken, SavedMeeting.Lines(Finished("## 重點\n- 甲")));

    [Fact]
    public void Replaces_the_whole_summary_and_nothing_else()
    {
        var updated = SavedMeeting.WithSummary(Finished("## 重點\n- 舊的\n\n## 待辦\n- 舊的"), "## 重點\n- 新的", Labels);

        Assert.Contains("## 摘要\n\n## 重點\n- 新的\n\n## 逐字稿\n\n- `00:00:04`", updated);
        Assert.DoesNotContain("舊的", updated);
        Assert.DoesNotContain("未涵蓋", updated);
        Assert.StartsWith("# 會議紀錄：週會\n", updated);
        Assert.Equal(Spoken, SavedMeeting.Lines(updated));
    }

    [Fact]
    public void A_recording_that_never_finished_gets_the_headings()
    {
        var raw = MeetingDocument.Header("週會", new DateTime(2026, 12, 30, 14, 0, 0), Labels) + "\n"
            + MeetingDocument.Line(Spoken[0], Labels) + "\n";

        var updated = SavedMeeting.WithSummary(raw, "內容", Labels);

        Assert.Contains("## 摘要\n\n內容\n\n## 逐字稿\n\n- `00:00:04` **我**：第一句", updated);
    }

    [Fact]
    public void Reads_what_a_card_shows()
    {
        var info = SavedMeeting.Read(Finished("## 重點\n- 甲案通過\n\n## 待辦\n無"));

        Assert.Equal(("週會", "2026-12-30 14:00", "01:02:00", "甲案通過"), (info.Title, info.Started, info.Duration, info.Preview));
        Assert.StartsWith("## 重點", info.Summary);
        Assert.DoesNotContain("逐字稿", info.Summary);
    }

    [Theory]
    [InlineData("無")]
    [InlineData("无")]
    [InlineData("None")]
    public void A_card_skips_a_section_that_says_nothing(string nothing) =>
        Assert.Equal("甲案通過", SavedMeeting.Read(Finished($"## 重點\n{nothing}\n\n## 待辦\n- 甲案通過")).Preview);

    [Fact]
    public void An_unfinished_recording_has_no_summary_and_no_length()
    {
        var info = SavedMeeting.Read(MeetingDocument.Header("", new DateTime(2026, 12, 30, 14, 0, 0), Labels) + "\n"
            + MeetingDocument.Line(Spoken[0], Labels) + "\n");

        Assert.Equal(("會議紀錄", "2026-12-30 14:00", "", "", ""), (info.Title, info.Started, info.Duration, info.Summary, info.Preview));
    }

    [Fact]
    public void The_previous_version_is_kept_beside_the_file()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "m.md");
        File.WriteAllText(path, "before");

        SavedMeeting.Overwrite(path, "after");

        Assert.Equal("after", File.ReadAllText(path));
        Assert.Equal("before", File.ReadAllText(path + ".bak"));
    }
}
