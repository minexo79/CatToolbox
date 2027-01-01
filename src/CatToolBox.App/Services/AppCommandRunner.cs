using CatToolBox.App.Apify;
using CatToolBox.App.Messages;
using CatToolBox.App.Startup;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Services;

/// <summary>Carries out an entry of <see cref="AppMenu"/>, whichever menu it was picked from.</summary>
public sealed class AppCommandRunner(MainWindowController window, AppExit exit, ApifyCoordinator coordinator, TerminalWindows terminals, MeetingCommands meetings)
{
    public (string Key, bool Enabled)? MenuState(AppCommand command) =>
        command == AppCommand.ToggleMeeting ? meetings.MenuEntry() : null;

    public void Run(AppCommand command)
    {
        switch (command)
        {
            case AppCommand.Open:
                window.ShowMain();
                break;
            case AppCommand.NewMonitor:
                terminals.Open(TerminalWindowKind.SerialMonitor);
                break;
            case AppCommand.NewConsole:
                terminals.Open(TerminalWindowKind.TextConsole);
                break;
            case AppCommand.ToggleMeeting:
                _ = meetings.ToggleAsync();
                break;
            case AppCommand.CheckPosts:
                if (coordinator.Validate() != MissingField.None)
                    window.ShowPage(AppPage.Apify);   // the page says what is missing
                _ = coordinator.RunAsync();
                break;
            case AppCommand.Exit:
                exit.Exit();
                break;
        }
    }
}
