namespace CatToolBox.Core.Calendar;

/// <summary>One event as it is cached and sent to the Pi. <see cref="EndMs"/> is exclusive; times are Unix milliseconds.</summary>
public sealed record CalendarEvent(string Title, long StartMs, long EndMs, string Source, bool AllDay);

public enum CalendarLink { NotLinked, Linked, NeedsLogin }

public static class CalendarSourceIds
{
    public const string Google = "google";
    public const string Outlook = "outlook";
    /// <summary>Every CalDAV account (Nextcloud, Synology, …) is merged under this one kind.</summary>
    public const string CalDav = "caldav";
}

/// <summary>One calendar account. Implementations never open a browser from <see cref="FetchAsync"/>.</summary>
public interface ICalendarSource
{
    /// <summary>One of <see cref="CalendarSourceIds"/>.</summary>
    string Id { get; }
    CalendarLink Link { get; }
    /// <summary>The signed-in account for display; empty when not linked.</summary>
    string Account { get; }

    /// <summary>Interactive sign-in (system browser). Throws when it does not complete.</summary>
    Task ConnectAsync(CancellationToken ct);
    /// <summary>Forgets the account and its tokens on this PC.</summary>
    Task DisconnectAsync();
    /// <summary>
    /// The events overlapping [from, to), recurring ones expanded, cancelled and declined ones left out.
    /// Throws <see cref="CalendarLoginRequiredException"/> when the user has to sign in again.
    /// </summary>
    Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}

public sealed class CalendarLoginRequiredException : Exception
{
    public CalendarLoginRequiredException() : base("Calendar.Error.LoginRequired") { }
}

/// <summary>A sign-in that failed for a reason worth telling the user. <see cref="Detail"/> is for the log: status and error code only.</summary>
public sealed class CalendarConnectException(string key, string detail) : Exception(key)
{
    public string Key { get; } = key;
    public string Detail { get; } = detail;
}

/// <summary>The last successful result of each source, as stored in calendar\events.json.</summary>
public sealed record CalendarCacheData(DateTimeOffset? LastSuccess, Dictionary<string, List<CalendarEvent>> Events);

public interface ICalendarCache
{
    CalendarCacheData? Load();
    void Save(CalendarCacheData data);
}

/// <summary>What one push to the Pi contains: the linked kinds and the merged events.</summary>
public sealed record CalendarSnapshot(IReadOnlyList<string> Sources, IReadOnlyList<CalendarEvent> Events);

public interface ICalendarFeed
{
    /// <summary>Null until there is something that may replace the Pi's list (a cache, a successful fetch or a disconnect).</summary>
    CalendarSnapshot? Snapshot();
    event EventHandler? Changed;
}
