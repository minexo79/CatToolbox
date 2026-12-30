using CatToolBox.App.Startup;

namespace CatToolBox.App.Tests.Terminals;

public sealed class TerminalLaunchTests
{
    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "--smoke", "x.txt" }, null)]
    [InlineData(new[] { "--open" }, null)]
    [InlineData(new[] { "--new-monitor" }, AppCommand.NewMonitor)]
    [InlineData(new[] { "--new-console" }, AppCommand.NewConsole)]
    [InlineData(new[] { "--check-posts" }, AppCommand.CheckPosts)]
    [InlineData(new[] { "--exit" }, null)]
    public void Reads_which_command_the_command_line_asks_for(string[] args, AppCommand? expected) =>
        Assert.Equal(expected, AppMenu.Parse(args));

    [Fact]
    public void Taskbar_menu_is_the_tray_menu_without_open_meeting_and_exit() =>
        Assert.Equal(
            Enum.GetValues<AppCommand>().Except([AppCommand.Open, AppCommand.ToggleMeeting, AppCommand.Exit]),
            AppMenu.Items.Where(i => i.Argument is not null).Select(i => i.Command));
}
