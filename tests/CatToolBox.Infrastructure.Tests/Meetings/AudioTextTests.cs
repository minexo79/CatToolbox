using CatToolBox.Infrastructure.Meetings;

namespace CatToolBox.Infrastructure.Tests.Meetings;

public sealed class AudioTextTests
{
    [Fact]
    public void ToMono_averages_channels()
    {
        Assert.Equal([0.5f, -1f], AudioMath.ToMono([0f, 1f, -1f, -1f], 2));
        Assert.Equal([1f, 2f], AudioMath.ToMono([1f, 2f], 1));
    }

    [Fact]
    public void ToTraditional_converts_and_keeps_english()
    {
        Assert.Equal("測試 API 的會議", ChineseText.ToTraditional("测试 API 的会议"));
        Assert.Equal("", ChineseText.ToTraditional(""));
    }

    // Windows leaves characters that are also valid Traditional ones; these are the everyday words it misses.
    [Theory]
    [InlineData("什么怎么这么", "什麼怎麼這麼")]
    [InlineData("后来然后以后", "後來然後以後")]
    [InlineData("皇后", "皇后")]
    [InlineData("三天后", "三天後")]
    [InlineData("明天后面", "明天後面")]
    [InlineData("阿里巴巴一日千里", "阿里巴巴一日千里")]
    [InlineData("这里里面哪里", "這裡裡面哪裡")]
    [InlineData("三公里的里程碑", "三公里的里程碑")]
    [InlineData("复杂重复回复", "複雜重複回復")]
    [InlineData("干净", "乾淨")]
    public void ToTraditional_fixes_the_words_Windows_misses(string simplified, string expected) =>
        Assert.Equal(expected, ChineseText.ToTraditional(simplified));
}
