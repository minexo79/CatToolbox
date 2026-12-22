using Ical.Net;
using IcalEvent = Ical.Net.CalendarComponents.CalendarEvent;
using Ical.Net.DataTypes;
using CatToolBox.Core.Calendar;
using IcalCalendar = Ical.Net.Calendar;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>Turns the iCalendar text a CalDAV server returns into our events: recurring ones expanded here, cancelled and declined ones left out.</summary>
internal static class CalDavEvents
{
    /// <param name="user">The login name; an attendee with this address that declined hides the event.</param>
    public static IReadOnlyList<CatToolBox.Core.Calendar.CalendarEvent> Parse(string ics, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone, string user)
    {
        IcalCalendar calendar;
        try
        {
            calendar = IcalCalendar.Load(ics) ?? throw new FormatException();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [];   // one unreadable object must not hide the others
        }

        var result = new List<CatToolBox.Core.Calendar.CalendarEvent>();
        var window = new CalDateTime(from.UtcDateTime, "UTC");
        var limit = new CalDateTime(to.UtcDateTime, "UTC");
        try
        {
            foreach (var occurrence in calendar.GetOccurrences<IcalEvent>(window).TakeWhile(o => o.Period.StartTime.AsUtc < limit.AsUtc))
            {
                if (occurrence.Source is not IcalEvent e || Excluded(e, user))
                    continue;
                var start = occurrence.Period.StartTime;
                var end = occurrence.Period.EffectiveEndTime ?? start;
                if (!start.HasTime)
                {
                    var first = DateOnly.FromDateTime(start.Value);
                    var last = DateOnly.FromDateTime(end.Value);
                    if (last <= first)
                        last = first.AddDays(1);
                    result.Add(CalendarRules.AllDay(e.Summary ?? "", first, last, CalendarSourceIds.CalDav, zone));
                    continue;
                }
                var s = Ms(start, zone);
                result.Add(new(e.Summary ?? "", s, Math.Max(s, Ms(end, zone)), CalendarSourceIds.CalDav, false));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A recurrence rule or zone Ical.Net cannot expand: keep what was read so far; one bad object must not fail the whole account.
        }
        return result;
    }

    private static bool Excluded(IcalEvent e, string user)
    {
        if (string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            return true;
        return e.Attendees.Any(a => string.Equals(a.ParticipationStatus, "DECLINED", StringComparison.OrdinalIgnoreCase)
            && user.Length > 0 && a.Value?.ToString().EndsWith(user, StringComparison.OrdinalIgnoreCase) == true);
    }

    // A floating time (no zone, no Z) means the time on the user's own clock.
    private static long Ms(CalDateTime time, TimeZoneInfo zone)
    {
        if (time.IsFloating)
        {
            var local = DateTime.SpecifyKind(time.Value, DateTimeKind.Unspecified);
            return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUnixTimeMilliseconds();
        }
        return new DateTimeOffset(time.AsUtc, TimeSpan.Zero).ToUnixTimeMilliseconds();
    }
}
