using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Sends the open todos to the Pi, the same way <see cref="CalendarPusher"/> sends the calendar.
/// An older Pi answers <c>bad_type</c> to <c>todo.list</c>; the client ignores that and keeps the connection.
/// </summary>
public sealed class TodoPusher(AgentClient client, ITodoFeed feed, ILogger<TodoPusher> log, TimeSpan? gap = null)
    : FeedPusher(client, h => feed.Changed += h, h => feed.Changed -= h, log, "the todo list", gap)
{
    protected override Task PushAsync(long connection, CancellationToken ct) =>
        feed.Snapshot() is { } snapshot ? SendAllAsync(TodoFrames.Build(snapshot), connection, ct) : Task.CompletedTask;
}
