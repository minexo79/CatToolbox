using NSubstitute;
using CatToolBox.Core.Meetings;

namespace CatToolBox.Core.Tests.Meetings;

public class ReplyCleaningTests
{
    private static readonly MeetingLabels Labels = new("會議紀錄", "開始", "長度", "總結", "逐字稿", "我", "其他人", "未涵蓋");

    private static async Task<SummaryProgress> Summarise(string reply)
    {
        var llm = Substitute.For<ILlmClient>();
        llm.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(reply);
        return await new MeetingSummarizer(llm, "繁體中文", Labels)
            .UpdateAsync("舊的", [new TranscriptLine(TimeSpan.Zero, Speaker.Me, "一句")], default);
    }

    [Theory]
    [InlineData("## 重點\n- 甲", "## 重點\n- 甲")]
    [InlineData("<think>我想想\n## 草稿</think>\n## 重點\n- 甲", "## 重點\n- 甲")]
    [InlineData("<thinking>a</thinking><think>b</think>## 重點", "## 重點")]
    [InlineData("前面被吃掉開頭的推理</think>\n## 重點", "## 重點")]
    [InlineData("```markdown\n## 重點\n- 甲\n```", "## 重點\n- 甲")]
    [InlineData("<think>x</think>\n```\n## 重點\n```", "## 重點")]
    [InlineData("## 重點\n- 討論 <think> 標籤", "## 重點\n- 討論 <think> 標籤")]
    [InlineData("## 重點\n```\ncode\n```", "## 重點\n```\ncode\n```")]
    public async Task Keeps_only_the_minutes(string reply, string expected) =>
        Assert.Equal(expected, (await Summarise(reply)).Summary.ReplaceLineEndings("\n"));

    [Theory]
    [InlineData("<think>推理到一半就被截斷")]
    [InlineData("<think>只有推理</think>")]
    public async Task A_reply_with_no_minutes_fails_and_keeps_the_previous_ones(string reply)
    {
        var failure = await Assert.ThrowsAsync<SummaryException>(() => Summarise(reply));
        Assert.Equal("舊的", failure.Progress.Summary);
    }
}
