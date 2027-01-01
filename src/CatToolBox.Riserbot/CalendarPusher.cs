using CatToolBox.Core.Calendar;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Sends the calendar list to the Pi (see <see cref="FeedPusher"/>): take the current snapshot (none yet: wait) → send its
/// frames, 100 ms apart. The next Online sends the whole list again from seq 0.
/// </summary>
public sealed class CalendarPusher(AgentClient client, ICalendarFeed feed, ILogger<CalendarPusher> log, TimeSpan? gap = null)
    : FeedPusher(client, h => feed.Changed += h, h => feed.Changed -= h, log, "the calendar", gap)
{
    protected override Task PushAsync(long connection, CancellationToken ct) =>
        feed.Snapshot() is { } snapshot ? SendAllAsync(CalendarFrames.Build(snapshot), connection, ct) : Task.CompletedTask;
}
