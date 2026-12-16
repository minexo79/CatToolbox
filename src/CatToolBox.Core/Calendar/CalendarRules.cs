namespace CatToolBox.Core.Calendar;

/// <summary>The pure rules of the calendar sync: range, all-day conversion, titles, merging.</summary>
public static class CalendarRules
{
    public const int MaxEvents = 100;
    public const int MaxTitle = 80;
    public const int Days = 7;

    /// <summary>Local midnight today up to local midnight seven days later.</summary>
    public static (DateTimeOffset From, DateTimeOffset To) Range(DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        return (Midnight(today, zone), Midnight(today.AddDays(Days), zone));
    }

    /// <summary>An all-day event: local midnight of the first day to local midnight of <paramref name="endExclusive"/>.</summary>
    public static CalendarEvent AllDay(string title, DateOnly start, DateOnly endExclusive, string source, TimeZoneInfo zone) =>
        new(title, Midnight(start, zone).ToUnixTimeMilliseconds(), Midnight(endExclusive, zone).ToUnixTimeMilliseconds(), source, true);

    public static DateTimeOffset Midnight(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        if (zone.IsInvalidTime(local))   // a zone whose DST starts at midnight
            local = local.AddHours(1);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>1–80 UTF-16 code units, control characters as spaces, no split surrogate pair; blank becomes <paramref name="noTitle"/>.</summary>
    public static string Title(string? raw, string noTitle)
    {
        var text = new string([.. (raw ?? "").Select(c => char.IsControl(c) ? ' ' : c)]).Trim();
        if (text.Length == 0)
            text = noTitle;
        if (text.Length > MaxTitle)
            text = text[..MaxTitle];
        return char.IsHighSurrogate(text[^1]) ? text[..^1] : text;
    }

    /// <summary>The events that touch [fromMs, toMs), cleaned, earliest first, at most 100.</summary>
    public static IReadOnlyList<CalendarEvent> Merge(IEnumerable<CalendarEvent> events, long fromMs, long toMs, string noTitle) =>
        [.. events
            .Select(e => e with { Title = Title(e.Title, noTitle), EndMs = Math.Max(e.StartMs, e.EndMs) })
            .Where(e => e.StartMs < toMs && (e.EndMs > fromMs || e.StartMs >= fromMs))
            .OrderBy(e => e.StartMs)
            .Take(MaxEvents)];
}
