using CatToolBox.App.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class TerminalLaunchTests
{
    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "--smoke", "x.txt" }, null)]
    [InlineData(new[] { "--new-monitor" }, TerminalWindowKind.SerialMonitor)]
    [InlineData(new[] { "--new-console" }, TerminalWindowKind.TextConsole)]
    public void Reads_which_window_the_command_line_asks_for(string[] args, TerminalWindowKind? expected) =>
        Assert.Equal(expected, TerminalLaunch.Parse(args));
}
