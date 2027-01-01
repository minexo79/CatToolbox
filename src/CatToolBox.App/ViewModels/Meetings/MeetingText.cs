using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.ViewModels.Meetings;

/// <summary>The words a meeting is written in; the page and the tray menu start meetings with the same ones.</summary>
public static class MeetingText
{
    public static MeetingLabels CurrentLabels()
    {
        var t = Translator.Instance;
        return new(t.Get("Meeting.Doc.Heading"), t.Get("Meeting.Doc.Started"), t.Get("Meeting.Doc.Duration"),
            t.Get("Meeting.Doc.Summary"), t.Get("Meeting.Doc.Transcript"), t.Get("Meeting.Doc.Me"),
            t.Get("Meeting.Doc.Others"), t.Get("Meeting.Doc.NotCovered"));
    }

    /// <summary>One line on the state of the speech model.</summary>
    public static string ModelState(ISpeechModelStore models)
    {
        var t = Translator.Instance;
        return models.State switch
        {
            Core.Meetings.ModelState.Ready => t.Get("Meeting.Model.Ready"),
            Core.Meetings.ModelState.Downloading => t.Get("Meeting.Model.Downloading", (int)Math.Round(models.Progress * 100)),
            _ => t.Get("Meeting.Model.Missing", models.DownloadBytes / 1_000_000),
        };
    }

    /// <returns>What to tell the user when the download failed; empty when it finished or was cancelled.</returns>
    public static async Task<string> DownloadModelAsync(ISpeechModelStore models)
    {
        try
        {
            await models.DownloadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            return Translator.Instance.Get("Meeting.Model.Failed", ex.Message);
        }

        return "";
    }

    /// <summary>The language the summary is asked for, as the model is told.</summary>
    public static string SummaryLanguage(AppSettings settings) =>
        settings.Language switch
        {
            AppLanguages.TraditionalChinese => "繁體中文（台灣用語）",
            AppLanguages.SimplifiedChinese => "简体中文",
            _ => "English",
        };
}
