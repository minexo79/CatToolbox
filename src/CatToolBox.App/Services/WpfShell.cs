using CatToolBox.App.Messages;
using CatToolBox.App.Terminals;

namespace CatToolBox.App.Services;

/// <summary>The Windows side of <see cref="IAppShell"/>: the main window, the extra terminal windows and the real exit.</summary>
public sealed class WpfShell(MainWindowController window, AppExit exit, TerminalWindows terminals) : IAppShell
{
    public void ShowMain() => window.ShowMain();

    public void ShowPage(AppPage page) => window.ShowPage(page);

    public void OpenTerminal(TerminalWindowKind kind) => terminals.Open(kind);

    public void Exit() => exit.Exit();
}
