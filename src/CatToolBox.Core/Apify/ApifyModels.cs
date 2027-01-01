namespace CatToolBox.Core.Apify;

/// <summary>Where the runs come from: an Apify Task or an Actor. The numbers are stored in settings.json.</summary>
public enum ApifySourceKind
{
    Task = 0,
    Actor = 1,
}

/// <summary>One post found in a dataset.</summary>
public sealed record ApifyPost
{
    /// <summary>The de-duplication key (shortCode first).</summary>
    public string Id { get; init; } = "";

    public string Owner { get; init; } = "";
    public string Caption { get; init; } = "";
    public string? Url { get; init; }

    /// <summary>The post photo (first picture), when the actor returns one; shown inside the notification.</summary>
    public string? ImageUrl { get; init; }
    public DateTimeOffset? PostedAt { get; init; }
    public string? MatchedKeyword { get; init; }

    /// <summary>Local time the match was found.</summary>
    public DateTime FoundAt { get; init; }
}

/// <summary>What the post-alert tool is configured to do (the token is kept separately, encrypted).</summary>
public sealed record ApifySettings
{
    public const string DefaultNotificationTitle = "{帳號}｜{關鍵字}";
    public const string DefaultNotificationBody = "{內文}";
    public const string DefaultNotificationTitleCn = "{账号}｜{关键词}";
    public const string DefaultNotificationBodyCn = "{内容}";
    public const string DefaultNotificationTitleEn = "{account} | {keyword}";
    public const string DefaultNotificationBodyEn = "{content}";

    public const int MinPollMinutes = 5;
    /// <summary>One week; timers cannot wait longer than about 49 days.</summary>
    public const int MaxPollMinutes = 10080;
    public const int MaxRunsToCheck = 20;

    public ApifySourceKind SourceKind { get; init; } = ApifySourceKind.Task;

    /// <summary>Task or Actor id; "username~name" works too.</summary>
    public string SourceId { get; init; } = "";

    /// <summary>How many recent successful runs each check reads.</summary>
    public int RunsToCheck { get; init; } = 3;

    public int PollIntervalMinutes { get; init; } = 30;

    public IReadOnlyList<string> Keywords { get; init; } =
    [
        "攝影志工", "志工攝影", "攝影組", "攝影師招募", "招募攝影", "徵攝影",
        "媒體組", "媒體志工", "紀錄志工", "記錄志工", "影像紀錄",
        "photographer", "photo volunteer", "photography volunteer",
    ];

    public IReadOnlyList<string> ExcludeKeywords { get; init; } = [];

    public bool AutoStartPolling { get; init; } = true;
    public bool NotificationsEnabled { get; init; } = true;
    public string NotificationTitleTemplate { get; init; } = DefaultNotificationTitle;
    public string NotificationBodyTemplate { get; init; } = DefaultNotificationBody;

    /// <summary>Returns a copy with every value forced into its allowed range and no nulls.</summary>
    public ApifySettings Normalize() => this with
    {
        SourceKind = Enum.IsDefined(SourceKind) ? SourceKind : ApifySourceKind.Task,
        SourceId = SourceId?.Trim() ?? "",
        RunsToCheck = Math.Clamp(RunsToCheck, 1, MaxRunsToCheck),
        PollIntervalMinutes = Math.Clamp(PollIntervalMinutes, MinPollMinutes, MaxPollMinutes),
        Keywords = KeywordMatcher.Clean(Keywords),
        ExcludeKeywords = KeywordMatcher.Clean(ExcludeKeywords),
        NotificationTitleTemplate = NotificationTitleTemplate ?? DefaultNotificationTitle,
        NotificationBodyTemplate = NotificationBodyTemplate ?? DefaultNotificationBody,
    };
}
