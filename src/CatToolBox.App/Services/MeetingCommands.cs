using System.IO;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels.Meetings;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Services;

/// <summary>Start / stop from the tray menu or the floating button, without opening the window.</summary>
public sealed class MeetingCommands
{
    private readonly MeetingSession _session;
    private readonly IToastService _toasts;
    private readonly Action<AppPage> _showPage;
    private readonly ISettingsService _settings;

    public MeetingCommands(MeetingSession session, IToastService toasts, Action<AppPage> showPage, ISettingsService settings)
    {
        _session = session;
        _toasts = toasts;
        _showPage = showPage;
        _settings = settings;
        // A meeting may run with no window open, so lost audio is also announced.
        session.Notice += problem => Toast(Translator.Instance.Get(problem));
    }

    /// <summary>The menu entry as it should look now.</summary>
    public (string Key, bool Enabled) MenuEntry() => _session.State switch
    {
        MeetingState.Idle => ("Tray.MeetingStart", true),
        MeetingState.Starting => ("Tray.MeetingStart", false),
        MeetingState.Recording => ("Tray.MeetingStop", true),
        _ => ("Tray.MeetingStop", false),
    };

    public async Task ToggleAsync()
    {
        var t = Translator.Instance;
        if (_session.State == MeetingState.Recording)
        {
            // With no window open, the wait for the last summary would look like nothing happening.
            if (_settings.Current.Meeting.Provider != LlmProvider.None)
                Toast(t.Get("Meeting.Waiting.Stopping"));
            if (await _session.StopAsync() is { } result)
                Toast(t.Get(result.Saved ? "Meeting.Saved" : "Meeting.SaveFailed", Path.GetFileName(result.FilePath)));
            return;
        }

        var started = await _session.StartAsync("", MeetingText.CurrentLabels(), MeetingText.SummaryLanguage(_settings.Current));
        if (started == StartResult.Started)
            Toast(_session.Problem.Length == 0 ? t.Get("Meeting.Toast.Started") : $"{t.Get("Meeting.Toast.Started")}\n{t.Get(_session.Problem)}");
        else if (started != StartResult.Busy)
            _showPage(AppPage.Meeting);   // the page says why
    }

    private void Toast(string message) =>
        _toasts.Show(Translator.Instance.Get("Nav.Meeting"), message, () => _showPage(AppPage.Meeting));
}
