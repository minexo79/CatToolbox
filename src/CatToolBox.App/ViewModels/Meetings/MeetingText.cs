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

    /// <summary>The language the summary is asked for, as the model is told.</summary>
    public static string SummaryLanguage(AppSettings settings) =>
        settings.Language == AppLanguages.TraditionalChinese ? "繁體中文（台灣用語）" : "English";
}
