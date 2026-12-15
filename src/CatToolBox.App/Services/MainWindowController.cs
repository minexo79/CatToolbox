using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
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
public sealed class MainWindowController(ISettingsService settings, AppExit exit, IMessenger messenger)
{
    private Window? _window;

    public void Attach(Window window) => _window = window;

    public void ShowMain()
    {
        if (_window is null)
            return;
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
    ///   exit requested OR CloseToTray is off? -- yes --> window really closes
    ///     | no                                          (app ends if it was the last window)
    ///     v
    ///   cancel the close, Hide() --> stays in tray, checks keep running
    /// </summary>
    public void HandleClosing(CancelEventArgs e)
    {
        if (exit.IsExiting || !settings.Current.CloseToTray)
            return;
        e.Cancel = true;
        _window?.Hide();
    }
}
