using CatToolBox.App.Apify;
using CatToolBox.App.Messages;
using CatToolBox.App.Startup;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Services;

/// <summary>Carries out an entry of <see cref="AppMenu"/>, whichever menu it was picked from.</summary>
public sealed class AppCommandRunner(IAppShell shell, ApifyCoordinator coordinator)
{
    public void Run(AppCommand command)
    {
        switch (command)
        {
            case AppCommand.Open:
                shell.ShowMain();
                break;
            case AppCommand.NewMonitor:
                shell.OpenTerminal(TerminalWindowKind.SerialMonitor);
                break;
            case AppCommand.NewConsole:
                shell.OpenTerminal(TerminalWindowKind.TextConsole);
                break;
            case AppCommand.CheckPosts:
                if (coordinator.Validate() != MissingField.None)
                    shell.ShowPage(AppPage.Apify);   // the page says what is missing
                _ = coordinator.RunAsync();
                break;
            case AppCommand.Exit:
                shell.Exit();
                break;
        }
    }
}
