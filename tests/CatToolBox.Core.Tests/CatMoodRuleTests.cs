using CatToolBox.Core.Services;

namespace CatToolBox.Core.Tests;

public sealed class CatMoodRuleTests
{
    [Theory]
    [InlineData(0, CatMood.Happy)]
    [InlineData(2, CatMood.Happy)]
    [InlineData(3, CatMood.Blank)]
    [InlineData(7, CatMood.Blank)]
    [InlineData(8, CatMood.Sad)]
    [InlineData(100, CatMood.Sad)]
    public void The_more_open_todos_the_sadder_the_cat(int open, CatMood expected) =>
        Assert.Equal(expected, CatMoodRule.FromOpenTodos(open));
}
