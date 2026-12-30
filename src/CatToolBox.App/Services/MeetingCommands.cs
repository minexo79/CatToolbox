using System.IO;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels.Meetings;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Services;

/// <summary>Start / stop from the tray menu or the floating button, without opening the window.</summary>
public sealed class MeetingCommands(MeetingSession session, IToastService toasts, Action<AppPage> showPage, ISettingsService settings)
{
    /// <summary>The menu entry as it should look now.</summary>
    public (string Key, bool Enabled) MenuEntry() => session.State switch
    {
        MeetingState.Idle => ("Tray.MeetingStart", true),
        MeetingState.Starting => ("Tray.MeetingStart", false),
        MeetingState.Recording => ("Tray.MeetingStop", true),
        _ => ("Tray.MeetingStop", false),
    };

    public async Task ToggleAsync()
    {
        var t = Translator.Instance;
        void Toast(string message) => toasts.Show(t.Get("Nav.Meeting"), message, () => showPage(AppPage.Meeting));

        if (session.State == MeetingState.Recording)
        {
            if (await session.StopAsync() is { } result)
                Toast(t.Get("Meeting.Saved", Path.GetFileName(result.FilePath)));
            return;
        }

        var started = await session.StartAsync("", MeetingText.CurrentLabels(), MeetingText.SummaryLanguage(settings.Current));
        if (started == StartResult.Started)
            Toast(t.Get("Meeting.Toast.Started"));
        else if (started != StartResult.Busy)
            showPage(AppPage.Meeting);   // the page says why
    }
}
