using CatToolBox.App.Startup;
using Xunit;

namespace CatToolBox.App.Tests;

public class LaunchOptionsTests
{
    [Theory]
    [InlineData(new[] { "--minimized" }, true)]
    [InlineData(new[] { "--check-posts", "--minimized" }, true)]
    [InlineData(new[] { "--check-posts" }, false)]
    [InlineData(new string[0], false)]
    public void StartMinimized_follows_the_switch(string[] args, bool expected) =>
        Assert.Equal(expected, LaunchOptions.StartMinimized(args));
}
