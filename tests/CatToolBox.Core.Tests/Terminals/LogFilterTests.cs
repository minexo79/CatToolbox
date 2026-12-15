using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class LogFilterTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Empty_keyword_matches_everything(string? keyword) => Assert.True(LogFilter.Matches("anything", keyword));

    [Fact]
    public void Matching_ignores_case() => Assert.True(LogFilter.Matches("Boot OK", "boot"));

    [Fact]
    public void Line_without_the_keyword_does_not_match() => Assert.False(LogFilter.Matches("boot ok", "error"));
}
