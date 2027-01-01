using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Apify;

/// <summary>Texts of the post-alert tool that depend on the current language.</summary>
public static class ApifyText
{
    public static string Owner(string owner) =>
        string.IsNullOrEmpty(owner) ? Translator.Instance.Get("Apify.Post.UnknownAccount") : "@" + owner;

    /// <summary>A template that is blank or still a default follows the language; a custom one is kept.</summary>
    public static string TitleTemplate(string? template) =>
        Localized(template, ApifySettings.DefaultNotificationTitle, ApifySettings.DefaultNotificationTitleCn, ApifySettings.DefaultNotificationTitleEn);

    public static string BodyTemplate(string? template) =>
        Localized(template, ApifySettings.DefaultNotificationBody, ApifySettings.DefaultNotificationBodyCn, ApifySettings.DefaultNotificationBodyEn);

    private static string Localized(string? template, string traditional, string simplified, string english)
    {
        if (!string.IsNullOrWhiteSpace(template) && template != traditional && template != simplified && template != english)
            return template;
        return Translator.Instance.Language switch
        {
            AppLanguages.English => english,
            AppLanguages.SimplifiedChinese => simplified,
            _ => traditional,
        };
    }
}
