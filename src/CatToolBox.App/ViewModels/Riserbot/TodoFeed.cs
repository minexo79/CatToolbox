using CatToolBox.App.Messages;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Riserbot;
using CatToolBox.Core.Services;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// The open todos for the Pi. Loads once at <see cref="Start"/> and again, a moment after the last one, whenever a todo
/// changes (<see cref="TodoChanged"/> arrives in bursts, e.g. while the user ticks several). Done, archived and deleted todos are not sent.
/// </summary>
public sealed class TodoFeed : ITodoFeed, IRecipient<TodoChanged>
{
    private readonly TodoService _todos;
    private readonly ILogger<TodoFeed> _log;
    private readonly TimeSpan _delay;
    private readonly object _gate = new();
    private TodoSnapshot? _snapshot;
    private CancellationTokenSource? _pending;

    public TodoFeed(TodoService todos, IMessenger messenger, ILogger<TodoFeed> log, TimeSpan? delay = null)
    {
        _todos = todos;
        _log = log;
        _delay = delay ?? TimeSpan.FromMilliseconds(500);
        messenger.Register(this);
    }

    public event EventHandler? Changed;

    public TodoSnapshot? Snapshot() { lock (_gate) return _snapshot; }

    /// <summary>Loads the list for the first time (call after the database exists).</summary>
    public void Start() => Schedule(TimeSpan.Zero);

    public void Receive(TodoChanged message) => Schedule(_delay);

    private void Schedule(TimeSpan delay)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            _pending?.Cancel();
            cts = _pending = new CancellationTokenSource();
        }
        _ = Task.Run(() => LoadAsync(delay, cts.Token));
    }

    private async Task LoadAsync(TimeSpan delay, CancellationToken ct)
    {
        try
        {
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, ct);
            var open = await _todos.ListAsync(new TodoFilter(View: TodoView.Open), ct);
            var items = open
                .Where(t => t.Status is TodoStatus.Todo or TodoStatus.InProgress)
                .Select(t => new TodoPushItem(t.Title, t.Priority, t.Status == TodoStatus.InProgress, t.DueDate?.ToUnixTimeMilliseconds()))
                .ToList();
            ct.ThrowIfCancellationRequested();
            lock (_gate)
            {
                if (_snapshot is not null && _snapshot.Todos.SequenceEqual(items))
                    return;   // nothing the Pi shows has changed (e.g. only a note was edited)
                _snapshot = new TodoSnapshot(items);
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _log.LogWarning("RiserBot: the todo list could not be read ({Error})", ex.GetType().Name);
        }
    }
}
