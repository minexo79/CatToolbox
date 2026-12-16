namespace CatToolBox.Core.Calendar;

/// <summary>The <c>Calendar</c> section of settings.json. The Google client secret and all tokens are stored encrypted on their own.</summary>
public sealed record CalendarSettings
{
    public static IReadOnlyList<int> Intervals { get; } = [1, 5, 10, 15];

    public string GoogleClientId { get; init; } = "";
    public string OutlookClientId { get; init; } = "";
    public int SyncIntervalMinutes { get; init; } = 5;

    public CalendarSettings Normalize() => this with
    {
        GoogleClientId = GoogleClientId?.Trim() ?? "",
        OutlookClientId = OutlookClientId?.Trim() ?? "",
        SyncIntervalMinutes = Intervals.Contains(SyncIntervalMinutes) ? SyncIntervalMinutes : 5,
    };
}
