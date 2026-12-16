using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.App.Services;

/// <summary>Remembers that the user chose "Exit" (as opposed to just closing the window to the tray).</summary>
public sealed class AppExit
{
    public bool IsExiting { get; private set; }

    public void Exit()
    {
        IsExiting = true;
        Application.Current.Shutdown();
    }
}

/// <summary>
/// Show / hide the main window. Closing the window hides it to the tray (when enabled in settings) so the
/// scheduled checks keep running; only <see cref="AppExit.Exit"/> really ends the process.
/// The window attaches itself, which avoids a DI cycle (window ← controller).
/// </summary>
public sealed class MainWindowController(ISettingsService settings, AppExit exit, IMessenger messenger, TerminalWindows terminals)
{
    private Window? _window;
    private bool _exitAfterTerminals;

    public void Attach(Window window)
    {
        _window = window;
        terminals.LastClosed += () =>
        {
            if (_exitAfterTerminals) exit.Exit();
        };
    }

    public void ShowMain()
    {
        if (_window is null)
            return;
        _exitAfterTerminals = false;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    /// <summary>Opens the window on a page (toast click).</summary>
    public void ShowPage(AppPage page)
    {
        ShowMain();
        messenger.Send(new NavigateRequest(page));
    }

    /// <summary>
    /// Flowchart of the window's close button (X):
    ///
    ///   user clicks X
    ///     |
    ///     v
    ///   exit requested, or CloseToTray is off and no terminal window is open? -- yes --> window really closes
    ///     | no                                          (app ends if it was the last window)
    ///     v
    ///   cancel the close, Hide() --> stays in tray (with CloseToTray off: until the last terminal window closes)
    /// </summary>
    public void HandleClosing(CancelEventArgs e)
    {
        if (exit.IsExiting)
            return;
        _exitAfterTerminals = !settings.Current.CloseToTray && terminals.OpenWindows.Count > 0;
        if (!settings.Current.CloseToTray && !_exitAfterTerminals)
            return;
        e.Cancel = true;
        _window?.Hide();
    }
}
