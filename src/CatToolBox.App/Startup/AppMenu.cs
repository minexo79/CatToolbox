namespace CatToolBox.App.Startup;

public enum AppCommand { Open, NewMonitor, NewConsole, ToggleMeeting, CheckPosts, Exit }

/// <summary>
/// The one definition of the menus shown when the tray icon or the taskbar icon is right-clicked.
/// The tray shows every item and runs it directly. The taskbar (jump list) shows the items with a switch and starts
/// the exe with it; Open and Exit are tray-only.
/// </summary>
public static class AppMenu
{
    public static IReadOnlyList<(AppCommand Command, string Key, string? Argument)> Items { get; } =
    [
        (AppCommand.Open, "Tray.Open", null),
        (AppCommand.NewMonitor, "JumpList.NewMonitor", "--new-monitor"),
        (AppCommand.NewConsole, "JumpList.NewConsole", "--new-console"),
        (AppCommand.ToggleMeeting, "Tray.MeetingStart", null),   // text and state follow the meeting
        (AppCommand.CheckPosts, "Tray.CheckNow", "--check-posts"),
        (AppCommand.Exit, "Tray.Exit", null),
    ];

    public static AppCommand? Parse(string[] args)
    {
        foreach (var item in Items)
            if (item.Argument is { } argument && args.Contains(argument))
                return item.Command;
        return null;
    }
}
