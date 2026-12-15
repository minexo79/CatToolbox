using System.Globalization;
using System.Text.Json;

namespace CatToolBox.Core.Apify;

/// <summary>
/// Turns one dataset item into an <see cref="ApifyPost"/>. Actors name their fields differently, so the common
/// names are tried in order. An item that cannot be used (only an error, no id, not an object) gives null and
/// a field of an unexpected type is ignored, so one bad item never stops a check.
/// </summary>
public static class PostParser
{
    public static ApifyPost? FromApifyItem(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
            return null;

        var shortCode = FirstString(item, "shortCode", "shortcode", "code");
        var caption = FirstString(item, "caption", "text", "description") ?? "";

        // A failed scrape returns an item holding only an error.
        if (item.TryGetProperty("error", out _) && caption.Length == 0)
            return null;

        var url = FirstString(item, "url", "postUrl", "inputUrl");
        if (url is null && shortCode is not null)
            url = $"https://www.instagram.com/p/{shortCode}/";

        var id = shortCode ?? FirstString(item, "id", "pk") ?? url;
        if (id is null)
            return null;

        return new ApifyPost
        {
            Id = id,
            Owner = FirstString(item, "ownerUsername", "username", "ownerFullName") ?? "",
            Caption = caption,
            Url = url,
            ImageUrl = FirstImage(item),
            PostedAt = FirstTime(item, "timestamp", "takenAt", "taken_at"),
        };
    }

    // The photo: a plain field first, then the first entry of an images list (plain strings or objects holding a url).
    private static string? FirstImage(JsonElement item)
    {
        var direct = FirstString(item, "displayUrl", "imageUrl", "thumbnailUrl", "image");
        if (direct is not null)
            return direct;
        if (item.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in images.EnumerateArray())
            {
                var url = entry.ValueKind switch
                {
                    JsonValueKind.String => entry.GetString(),
                    JsonValueKind.Object => FirstString(entry, "url", "displayUrl"),
                    _ => null,
                };
                if (!string.IsNullOrWhiteSpace(url))
                    return url;
            }
        }
        return null;
    }

    private static string? FirstString(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (!item.TryGetProperty(name, out var value))
                continue;
            var text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(text))
                return text;
        }
        return null;
    }

    // Apify times are UTC: ISO text, or Unix seconds / milliseconds.
    private static DateTimeOffset? FirstTime(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (!item.TryGetProperty(name, out var value))
                continue;
            if (value.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
                return parsed;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var unix))
            {
                try
                {
                    return unix > 100_000_000_000L
                        ? DateTimeOffset.FromUnixTimeMilliseconds(unix)
                        : DateTimeOffset.FromUnixTimeSeconds(unix);
                }
                catch (ArgumentOutOfRangeException)
                {
                    return null;
                }
            }
        }
        return null;
    }
}
