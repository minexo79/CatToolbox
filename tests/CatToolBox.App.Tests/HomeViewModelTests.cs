using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Messages;
using CatToolBox.App.Tests.Apify;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Services;

namespace CatToolBox.App.Tests;

[Collection("Translator")]
public sealed class HomeViewModelTests : IAsyncLifetime
{
    private readonly ApifyHarness _apify = new(complete: false);
    private AppFixture _f = null!;
    private HomeViewModel _sut = null!;

    public async Task InitializeAsync()
    {
        _f = await AppFixture.CreateAsync();
        _sut = _apify.CreateHome(_f.Todos, _f.Messenger);
    }

    public async Task DisposeAsync()
    {
        await _f.DisposeAsync();
        _apify.Dispose();
    }

    [Fact]
    public async Task Counts_open_todos_and_shows_the_first_few()
    {
        for (var i = 0; i < 7; i++)
            await _f.Todos.CreateAsync(new(Title: $"t{i}"));
        var done = await _f.Todos.CreateAsync(new(Title: "done"));
        await _f.Todos.SetStatusAsync(done.Id, Core.Enums.TodoStatus.Done);

        await _sut.ReloadAsync();

        Assert.Equal(7, _sut.OpenCount);
        Assert.Equal(HomeViewModel.PreviewCount, _sut.Preview.Count);
        Assert.True(_sut.HasOpenTodos);
    }

    [Fact]
    public async Task The_cat_gets_sadder_as_todos_pile_up_and_cheers_up_when_they_are_done()
    {
        await _sut.ReloadAsync();
        Assert.Equal(CatMood.Happy, _sut.Mood);

        for (var i = 0; i < 8; i++)
            await _f.Todos.CreateAsync(new(Title: $"t{i}"));
        _f.Messenger.Send(new TodoChanged());
        await _sut.WhenIdle;
        Assert.Equal(CatMood.Sad, _sut.Mood);

        var first = _f.List.Items.Count == 0 ? (await _f.Todos.ListAsync(new(), default))[0] : _f.List.Items[0];
        await _f.Todos.SetStatusAsync(first.Id, Core.Enums.TodoStatus.Done);
        _f.Messenger.Send(new TodoChanged());
        await _sut.WhenIdle;
        Assert.Equal(CatMood.Blank, _sut.Mood);
    }

    [Fact]
    public async Task Alert_count_is_the_number_of_caught_matches()
    {
        _apify.Store.AddMatch(new ApifyPost { Id = "a", Owner = "o", Caption = "c" });
        _apify.Store.AddMatch(new ApifyPost { Id = "b", Owner = "o", Caption = "c" });

        await _sut.ReloadAsync();

        Assert.Equal(2, _sut.AlertCount);
    }
}
