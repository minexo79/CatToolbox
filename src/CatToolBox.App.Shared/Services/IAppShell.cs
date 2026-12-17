using CatToolBox.App.Messages;
using CatToolBox.App.Terminals;

namespace CatToolBox.App.Services;

/// <summary>
/// What the shared code asks of the windows: the shell (WPF on Windows, Avalonia on macOS) decides how. Used by the
/// menus (<see cref="AppCommandRunner"/>) and by a clicked notification.
/// </summary>
public interface IAppShell
{
    /// <summary>Shows the main window (restoring it if hidden or minimised) and brings it to the front.</summary>
    void ShowMain();

    /// <summary>Shows the main window on <paramref name="page"/>.</summary>
    void ShowPage(AppPage page);

    /// <summary>Opens another serial monitor or text console window with its own connection.</summary>
    void OpenTerminal(TerminalWindowKind kind);

    /// <summary>Really ends the app (closing the main window may only hide it).</summary>
    void Exit();
}
