using System.Windows;
using CatToolBox.App.Views;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Desktop;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Services;

/// <summary>
/// Shows the floating button while the setting is on, and remembers where the user leaves it.
///   settings changed --> on and no window: create it | off and a window: close it
///   button dragged   --> position saved to settings.json
/// </summary>
public sealed class FloatingButtonService(ISettingsService settings, AppCommandRunner commands, MeetingSession meetings) : IDisposable
{
    private FloatingButtonWindow? _window;
    private AppContextMenu? _menu;

    public void Start()
    {
        settings.Changed += OnSettingsChanged;
        meetings.Changed += OnMeetingChanged;
        Apply();
    }

    /// <summary>The red dot stays until the meeting's file is saved.</summary>
    public static bool ShowsRecording(MeetingState state) => state is MeetingState.Recording or MeetingState.Stopping;

    /// <summary>The ring turns while the model loads and while the last summary is waited for.</summary>
    public static bool ShowsWaiting(MeetingState state) => state is MeetingState.Starting or MeetingState.Stopping;

    private void OnMeetingChanged(object? sender, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(ShowMeeting);

    private void ShowMeeting()
    {
        _window?.SetRecording(ShowsRecording(meetings.State));
        _window?.SetWaiting(ShowsWaiting(meetings.State));
        _menu?.Refresh();
    }

    // Settings can be saved from a background thread (the update check does).
    private void OnSettingsChanged(object? sender, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(Apply);

    private void Apply()
    {
        var wanted = settings.Current.ShowFloatingButton;
        if (wanted == (_window is not null))
            return;

        if (!wanted)
        {
            Close();
            return;
        }

        _menu = new AppContextMenu(commands.Run, commands.MenuState);
        _window = new FloatingButtonWindow(_menu.Menu, settings.Current.FloatingButtonPosition ?? FloatingPosition.Default);
        _window.Moved += position => settings.Update(settings.Current with { FloatingButtonPosition = position });
        // Alt+F4 closes only the window: the setting stays on, so the next start or settings change brings it back.
        _window.Closed += (_, _) => OnWindowClosed();
        _window.SetRecording(ShowsRecording(meetings.State));
        _window.SetWaiting(ShowsWaiting(meetings.State));
        _window.Show();
    }

    private void OnWindowClosed()
    {
        _window = null;
        _menu?.Dispose();
        _menu = null;
    }

    private void Close() => _window?.Close();

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        meetings.Changed -= OnMeetingChanged;
        Close();
    }
}
