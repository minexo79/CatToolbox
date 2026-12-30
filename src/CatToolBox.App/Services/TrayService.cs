using System.Drawing;
using System.Windows;
using Hardcodet.Wpf.TaskbarNotification;
using CatToolBox.App.Localization;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Services;

/// <summary>
/// The system-tray icon and its menu (<see cref="AppContextMenu"/>). Double-click opens the window.
/// The icon is the app icon (Assets/app.ico). The tooltip follows the current language.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly AppContextMenu _menu;

    private readonly MeetingSession _meetings;
    private readonly IUiDispatcher _ui;
    private MeetingState _state;

    public TrayService(MainWindowController window, AppCommandRunner commands, MeetingSession meetings, IUiDispatcher ui)
    {
        _meetings = meetings;
        _ui = ui;
        _menu = new AppContextMenu(commands.Run, commands.MenuState);
        _icon = new TaskbarIcon { Icon = LoadIcon(), ContextMenu = _menu.Menu };
        UpdateTexts();

        _icon.TrayMouseDoubleClick += (_, _) => window.ShowMain();
        Translator.Instance.LanguageChanged += OnLanguageChanged;
        meetings.Changed += OnMeetingChanged;
    }

    private static Icon LoadIcon()
    {
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))
            ?? throw new InvalidOperationException("Assets/app.ico is missing from the app resources.");
        using var stream = resource.Stream;
        return new Icon(stream);
    }

    // The tooltip says when a meeting is being recorded, so it is not forgotten.
    private void UpdateTexts() => _icon.ToolTipText = Translator.Instance.Get(
        _state is MeetingState.Recording or MeetingState.Stopping ? "Tray.Recording" : "App.Title");

    // Raised for every partial sentence, on any thread; only a change of state matters here.
    private void OnMeetingChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        if (_state == _meetings.State)
            return;
        _state = _meetings.State;
        _menu.Refresh();
        UpdateTexts();
    });

    private void OnLanguageChanged(object? sender, EventArgs e) => UpdateTexts();

    public void Dispose()
    {
        _meetings.Changed -= OnMeetingChanged;
        Translator.Instance.LanguageChanged -= OnLanguageChanged;
        _menu.Dispose();
        _icon.Dispose();
    }
}
