using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.App.Tests;

public sealed class TodoFeedTests : IAsyncLifetime
{
    private AppFixture _f = null!;
    private TodoFeed _sut = null!;

    public async Task InitializeAsync()
    {
        _f = await AppFixture.CreateAsync();
        _sut = new TodoFeed(_f.Todos, _f.Messenger, NullLogger<TodoFeed>.Instance, TimeSpan.FromMilliseconds(20));
    }

    public async Task DisposeAsync() => await _f.DisposeAsync();

    private static async Task<bool> UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(25);
        return condition();
    }

    [Fact]
    public void Nothing_is_offered_before_the_first_load() => Assert.Null(_sut.Snapshot());

    [Fact]
    public async Task Only_open_todos_are_sent_most_urgent_first()
    {
        await _f.Todos.CreateAsync(new("low", Priority: Priority.Low));
        await _f.Todos.CreateAsync(new("urgent", Priority: Priority.Urgent, DueDate: DateTimeOffset.FromUnixTimeMilliseconds(1797386400000)));
        var done = await _f.Todos.CreateAsync(new("done"));
        await _f.Todos.SetStatusAsync(done.Id, TodoStatus.Done);
        var gone = await _f.Todos.CreateAsync(new("gone"));
        await _f.Todos.DeleteAsync(gone.Id);

        _sut.Start();

        Assert.True(await UntilAsync(() => _sut.Snapshot() is not null));
        var todos = _sut.Snapshot()!.Todos;
        Assert.Equal(["urgent", "low"], todos.Select(t => t.Title));
        Assert.Equal(1797386400000, todos[0].DueMs);
    }

    [Fact]
    public async Task A_burst_of_changes_raises_one_Changed_with_the_new_list()
    {
        _sut.Start();
        Assert.True(await UntilAsync(() => _sut.Snapshot() is not null));
        var raised = 0;
        _sut.Changed += (_, _) => Interlocked.Increment(ref raised);

        await _f.Todos.CreateAsync(new("a"));
        await _f.Todos.CreateAsync(new("b"));
        _f.Messenger.Send(new TodoChanged());
        _f.Messenger.Send(new TodoChanged());

        Assert.True(await UntilAsync(() => _sut.Snapshot()!.Todos.Count == 2));
        await Task.Delay(150);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task A_change_that_does_not_show_on_the_Pi_raises_nothing()
    {
        var t = await _f.Todos.CreateAsync(new("a"));
        _sut.Start();
        Assert.True(await UntilAsync(() => _sut.Snapshot() is not null));
        var raised = 0;
        _sut.Changed += (_, _) => Interlocked.Increment(ref raised);

        t.Note = "only a note";
        await _f.Todos.UpdateAsync(t);
        _f.Messenger.Send(new TodoChanged());
        await Task.Delay(300);

        Assert.Equal(0, raised);
    }
}
