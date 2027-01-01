using System.Text.RegularExpressions;

namespace CatToolBox.Core.Apify;

/// <summary>Fills the user's notification template with a post. 把使用者的通知範本套到貼文上。</summary>
public static partial class NotificationTemplate
{
    private const int BodyPreviewLength = 200;

    [GeneratedRegex(@"\{(帳號|關鍵字|內文|账号|关键词|内容|正文|account|keyword|content)\}")]
    private static partial Regex Placeholder();

    /// <param name="fallback">Used when the template is blank.</param>
    public static string Render(string? template, string fallback, string ownerDisplay, ApifyPost post)
    {
        // One pass: a "{帳號}" that happens to be inside the post text is not replaced again.
        return Placeholder().Replace(string.IsNullOrWhiteSpace(template) ? fallback : template, m => m.Groups[1].Value switch
        {
            "帳號" or "账号" or "account" => ownerDisplay,
            "關鍵字" or "关键词" or "keyword" => post.MatchedKeyword ?? "",
            _ => Preview(post.Caption, BodyPreviewLength),
        });
    }

    /// <summary>One line, at most <paramref name="maxLength"/> characters, with "…" when cut.</summary>
    public static string Preview(string? text, int maxLength)
    {
        var oneLine = Spaces().Replace(text ?? "", " ").Trim();
        return oneLine.Length <= maxLength ? oneLine : oneLine[..maxLength] + "…";
    }

    [GeneratedRegex(@"[ \r\n]+")]
    private static partial Regex Spaces();
}
