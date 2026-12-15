using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;

namespace CatToolBox.App.Tests;

public sealed class TodoListViewModelTests : IAsyncLifetime
{
    private AppFixture _f = null!;

    public async Task InitializeAsync() => _f = await AppFixture.CreateAsync();
    public async Task DisposeAsync() => await _f.DisposeAsync();

    private async Task QuickAdd(string title)
    {
        _f.QuickAdd.Title = title;
        await _f.QuickAdd.AddCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;
    }

    [Fact]
    public void TC_APP_TODO_01_Quick_add_is_disabled_for_an_empty_title()
    {
        Assert.False(_f.QuickAdd.AddCommand.CanExecute(null));
        _f.QuickAdd.Title = "   ";
        Assert.False(_f.QuickAdd.AddCommand.CanExecute(null));
        _f.QuickAdd.Title = "x";
        Assert.True(_f.QuickAdd.AddCommand.CanExecute(null));
    }

    [Fact]
    public async Task TC_APP_TODO_02_Quick_add_shows_the_item_and_clears_the_input()
    {
        await QuickAdd("Call Mr. Wang");

        Assert.Equal(["Call Mr. Wang"], _f.List.Items.Select(t => t.Title));
        Assert.Equal("", _f.QuickAdd.Title);
    }

    [Fact]
    public async Task TC_APP_TODO_02_Quick_add_keeps_customer_source_and_customer()
    {
        _f.QuickAdd.CustomerSourceId = DefaultCustomerSources.LineId;
        _f.QuickAdd.CustomerName = "Mr. Wang";
        await QuickAdd("Reply on LINE");

        var item = Assert.Single(_f.List.Items);
        Assert.Equal(DefaultCustomerSources.LineId, item.CustomerSourceId);
        Assert.Equal("LINE", item.CustomerSource?.Name);
        Assert.Equal("Mr. Wang", item.CustomerName);
        Assert.Equal("", _f.QuickAdd.CustomerName);
    }

    [Fact]
    public async Task TC_APP_TODO_03_Filters_reload_the_list()
    {
        _f.QuickAdd.Priority = Priority.Urgent;
        await QuickAdd("printer broken");
        _f.QuickAdd.Priority = Priority.Low;
        await QuickAdd("order paper");

        _f.List.SearchText = "printer";
        await _f.List.WhenIdle;
        Assert.Equal(["printer broken"], _f.List.Items.Select(t => t.Title));

        _f.List.SearchText = "";
        _f.List.PriorityFilter = Priority.Low;
        await _f.List.WhenIdle;
        Assert.Equal(["order paper"], _f.List.Items.Select(t => t.Title));

        _f.List.PriorityFilter = null;
        _f.List.CategoryFilter = _f.List.CategoryFilters.Single(o => o.Uncategorized);
        await _f.List.WhenIdle;
        Assert.Equal(2, _f.List.Items.Count);

        _f.List.CategoryFilter = _f.List.CategoryFilters.First(o => o.Id is not null);
        await _f.List.WhenIdle;
        Assert.Empty(_f.List.Items);
    }

    [Fact]
    public async Task TC_APP_TODO_03_Switching_view_to_done_shows_only_done_items()
    {
        await QuickAdd("a");
        await _f.List.ToggleDoneCommand.ExecuteAsync(_f.List.Items[0]);
        await _f.List.WhenIdle;

        _f.List.SelectedView = TodoView.Done;
        await _f.List.WhenIdle;

        Assert.Equal(["a"], _f.List.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task TC_APP_TODO_04_Toggling_done_removes_the_item_from_the_open_view()
    {
        await QuickAdd("a");

        await _f.List.ToggleDoneCommand.ExecuteAsync(_f.List.Items[0]);
        await _f.List.WhenIdle;

        Assert.Empty(_f.List.Items);
    }

    [Fact]
    public async Task TC_APP_TODO_05_Delete_removes_the_item_and_can_be_undone()
    {
        await QuickAdd("a");
        Assert.False(_f.List.UndoDeleteCommand.CanExecute(null));

        await _f.List.DeleteCommand.ExecuteAsync(_f.List.Items[0]);
        await _f.List.WhenIdle;
        Assert.Empty(_f.List.Items);
        Assert.True(_f.List.UndoDeleteCommand.CanExecute(null));

        await _f.List.UndoDeleteCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;
        Assert.Equal(["a"], _f.List.Items.Select(t => t.Title));
        Assert.False(_f.List.UndoDeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task TC_APP_TODO_06_Selecting_opens_the_editor_and_save_persists_changes()
    {
        await QuickAdd("old title");

        _f.List.Selected = _f.List.Items[0];
        Assert.True(_f.Editor.IsOpen);
        Assert.Equal("old title", _f.Editor.Title);

        _f.Editor.Title = "new title";
        _f.Editor.Priority = Priority.Urgent;
        await _f.Editor.SaveCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;

        var item = Assert.Single(_f.List.Items);
        Assert.Equal("new title", item.Title);
        Assert.Equal(Priority.Urgent, item.Priority);
        Assert.False(_f.Editor.IsOpen);
    }

    [Fact]
    public async Task TC_APP_TODO_07_Cancel_writes_nothing_and_restores_the_fields()
    {
        await QuickAdd("keep me");
        _f.List.Selected = _f.List.Items[0];
        _f.Editor.Title = "typed but cancelled";

        _f.Editor.CancelCommand.Execute(null);

        Assert.Equal("keep me", _f.Editor.Title);
        Assert.False(_f.Editor.IsOpen);
        var stored = Assert.Single(await _f.Todos.ListAsync(new TodoFilter(View: TodoView.All)));
        Assert.Equal("keep me", stored.Title);
    }

    [Fact]
    public async Task TC_APP_TODO_08_Saving_an_empty_title_shows_an_error_and_writes_nothing()
    {
        await QuickAdd("valid");
        _f.List.Selected = _f.List.Items[0];
        _f.Editor.Title = "   ";

        await _f.Editor.SaveCommand.ExecuteAsync(null);

        Assert.NotNull(_f.Editor.ErrorMessage);
        Assert.True(_f.Editor.IsOpen);
        Assert.Equal("valid", Assert.Single(await _f.Todos.ListAsync(new TodoFilter(View: TodoView.All))).Title);
    }

    [Fact]
    public async Task TC_APP_TODO_09_TodoChanged_message_reloads_the_list()
    {
        await _f.Todos.CreateAsync(new NewTodo("created behind the view model's back"));
        Assert.Empty(_f.List.Items);

        _f.Messenger.Send(new TodoChanged());
        await _f.List.WhenIdle;

        Assert.Single(_f.List.Items);
    }

    [Fact]
    public async Task TC_APP_TODO_10_Restoring_from_the_trash_brings_the_item_back()
    {
        await QuickAdd("a");
        await _f.List.DeleteCommand.ExecuteAsync(_f.List.Items[0]);
        await _f.List.WhenIdle;

        _f.List.SelectedView = TodoView.Trash;
        await _f.List.WhenIdle;
        Assert.Single(_f.List.Items);

        await _f.List.RestoreCommand.ExecuteAsync(_f.List.Items[0]);
        await _f.List.WhenIdle;
        Assert.Empty(_f.List.Items); // no longer in the trash

        _f.List.SelectedView = TodoView.Open;
        await _f.List.WhenIdle;
        Assert.Equal(["a"], _f.List.Items.Select(t => t.Title));
    }
}
