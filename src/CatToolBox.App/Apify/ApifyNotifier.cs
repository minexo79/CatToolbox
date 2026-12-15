using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Apify;

/// <summary>
/// Turns a finished check into at most one toast:
///   first sync → one summary, opens the page;  one new post → the user's template, opens the post;
///   several → how many and from whom, opens the page.
/// </summary>
public sealed class ApifyNotifier(IToastService toast, IUrlOpener urls, IApifySettingsStore settings, Action showPage)
{
    private const string SampleUrl = "https://console.apify.com/";

    public void Notify(CheckResult result)
    {
        var matches = result.NewMatches;
        if (matches.Count == 0 || !settings.Current.NotificationsEnabled)
            return;

        var t = Translator.Instance;
        if (result.IsFirstSync)
            toast.Show(t.Get("Apify.Notify.FirstSyncTitle"), t.Get("Apify.Notify.FirstSyncText", matches.Count), showPage);
        else if (matches.Count == 1)
            ShowPost(matches[0], matches[0].Url);
        else
            toast.Show(t.Get("Apify.Notify.ManyTitle", matches.Count),
                string.Join(t.Get("Apify.Notify.ListSeparator"), matches.Select(p => ApifyText.Owner(p.Owner)).Distinct().Take(5)),
                showPage);
    }

    /// <summary>Previews the current templates with a made-up post, even when notifications are off.</summary>
    public void SendTest() => ShowPost(new ApifyPost
    {
        Owner = "example_club",
        MatchedKeyword = Translator.Instance.Get("Apify.Notify.SampleKeyword"),
        Caption = Translator.Instance.Get("Apify.Notify.SampleCaption"),
    }, SampleUrl);

    private void ShowPost(ApifyPost post, string? url)
    {
        var current = settings.Current;
        var title = ApifyText.TitleTemplate(current.NotificationTitleTemplate);
        var body = ApifyText.BodyTemplate(current.NotificationBodyTemplate);
        var owner = ApifyText.Owner(post.Owner);
        toast.Show(
            NotificationTemplate.Render(title, title, owner, post),
            NotificationTemplate.Render(body, body, owner, post),
            () => urls.Open(url),
            post.ImageUrl);
    }
}
