using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Abstractions;
using CommunityToolkit.Mvvm.Messaging;

namespace CatToolBox.Mac.Platform;

/// <summary>
/// The macOS side of <see cref="IAppShell"/>, and what the main window's close button does.
///
/// Flowchart of closing the main window (red button or ⌘W):
///
///   exit requested, or the system is shutting the app down (⌘Q, log out)? -- yes --> close
///     | no
///     v
///   "close to the menu bar" on? -- yes --> hide: the menu bar item, the Dock icon and the checks stay
///     | no
///     v
///   terminal windows open? -- yes --> hide, exit when the last one closes
///     | no
///     v
///   exit
///
/// The Dock icon clicked while the window is hidden shows it again (see App: ActivationKind.Reopen).
/// </summary>
public sealed class MacShell(ISettingsService settings, IMessenger messenger, MacTerminalWindows terminals) : IAppShell
{
    private Window? _main;
    private bool _exitAfterTerminals;

    public bool IsExiting { get; private set; }

    public void Attach(Window main)
    {
        _main = main;
        main.Closing += OnClosing;
        terminals.LastClosed += () =>
        {
            if (_exitAfterTerminals) Exit();
        };
    }

    public void ShowMain()
    {
        if (_main is null)
            return;
        _exitAfterTerminals = false;
        _main.Show();
        if (_main.WindowState == WindowState.Minimized)
            _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    public void ShowPage(AppPage page)
    {
        ShowMain();
        messenger.Send(new NavigateRequest(page));
    }

    public void OpenTerminal(TerminalWindowKind kind) => terminals.Open(kind);

    public void Exit()
    {
        if (IsExiting)
            return;
        IsExiting = true;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (IsExiting || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
            return;
        e.Cancel = true;
        var closeToMenuBar = settings.Current.CloseToTray;
        _exitAfterTerminals = !closeToMenuBar && terminals.OpenCount > 0;
        if (closeToMenuBar || _exitAfterTerminals)
            _main?.Hide();
        else
            Dispatcher.UIThread.Post(Exit);   // not from inside Closing
    }
}
