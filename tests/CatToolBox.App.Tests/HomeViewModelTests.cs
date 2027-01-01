using CommunityToolkit.Mvvm.Messaging;
using System.IO;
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

    [Theory]
    [InlineData(AppPage.Todos)]
    [InlineData(AppPage.Apify)]
    [InlineData(AppPage.SerialMonitor)]
    [InlineData(AppPage.TextConsole)]
    public void OpenPage_sends_a_NavigateRequest_for_that_page(AppPage page)
    {
        var seen = new List<AppPage>();
        var recipient = new object();
        _f.Messenger.Register<NavigateRequest>(recipient, (_, m) => seen.Add(m.Page));

        _sut.OpenPageCommand.Execute(page);

        Assert.Equal(new[] { page }, seen);
    }

    [Fact]
    public async Task Clicking_an_up_next_item_asks_for_that_todo()
    {
        var item = await _f.Todos.CreateAsync(new(Title: "call the vet"));
        var seen = new List<NavigateRequest>();
        var recipient = new object();
        _f.Messenger.Register<NavigateRequest>(recipient, (_, m) => seen.Add(m));

        _sut.OpenTodoCommand.Execute(item);

        Assert.Equal(new NavigateRequest(AppPage.Todos, item.Id), Assert.Single(seen));
    }

    private void Caught(string id, string? url = null) =>
        _apify.Store.AddMatch(new ApifyPost { Id = id, Owner = "club", Caption = $"post {id}", Url = url });

    [Fact]
    public async Task Shows_the_newest_few_alerts_next_to_the_todos()
    {
        for (var i = 0; i < 7; i++)
            Caught($"p{i}");

        await _sut.ReloadAsync();

        Assert.Equal(new[] { "p6", "p5", "p4", "p3", "p2" }, _sut.Alerts.Select(a => a.Post.Id));
        Assert.True(_sut.HasAlerts);
    }

    [Fact]
    public async Task Clicking_an_alert_opens_its_post_or_else_the_alerts_page()
    {
        Caught("without");
        Caught("with", "https://example.com/p/1");
        await _sut.ReloadAsync();
        var pages = new List<AppPage>();
        var recipient = new object();
        _f.Messenger.Register<NavigateRequest>(recipient, (_, m) => pages.Add(m.Page));

        _sut.OpenAlertCommand.Execute(_sut.Alerts[0]);
        Assert.Equal(new[] { "https://example.com/p/1" }, _apify.Opened);
        Assert.Empty(pages);

        _sut.OpenAlertCommand.Execute(_sut.Alerts[1]);
        Assert.Equal(new[] { AppPage.Apify }, pages);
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
    public async Task Caught_alerts_do_not_change_the_cat_mood()
    {
        for (var i = 0; i < 20; i++)
            _apify.Store.AddMatch(new ApifyPost { Id = $"p{i}", Owner = "o", Caption = "c" });

        await _sut.ReloadAsync();

        Assert.Equal(20, _sut.AlertCount);
        Assert.Equal(CatMood.Happy, _sut.Mood);   // no open todos, so still happy however many alerts
    }

    [Fact]
    public async Task The_picture_follows_the_cat_breed_setting_and_the_mood()
    {
        using var root = new CatToolBox.TestSupport.TempRoot();
        var settings = new CatToolBox.Infrastructure.Settings.JsonSettingsService(
            root.Paths, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<CatToolBox.Infrastructure.Settings.JsonSettingsService>.Instance);
        var sut = _apify.CreateHome(_f.Todos, _f.Messenger, settings);
        await sut.ReloadAsync();

        Assert.Equal("/Assets/Cat/orange-happy.png", sut.CatImage);   // default breed

        settings.Update(settings.Current with { CatBreed = Core.Abstractions.CatBreed.Tuxedo });
        Assert.Equal("/Assets/Cat/tuxedo-happy.png", sut.CatImage);

        for (var i = 0; i < 8; i++)
            await _f.Todos.CreateAsync(new(Title: $"t{i}"));
        await sut.ReloadAsync();
        Assert.Equal("/Assets/Cat/tuxedo-sad.png", sut.CatImage);
    }

    [Fact]
    public void OpenPage_navigates_to_meeting_and_photos()
    {
        var pages = new List<CatToolBox.App.Messages.AppPage>();
        var recipient = new object();
        CommunityToolkit.Mvvm.Messaging.IMessengerExtensions.Register<CatToolBox.App.Messages.NavigateRequest>(_f.Messenger, recipient, (_, m) => pages.Add(m.Page));
        _sut.OpenPageCommand.Execute(CatToolBox.App.Messages.AppPage.Meeting);
        _sut.OpenPageCommand.Execute(CatToolBox.App.Messages.AppPage.Photos);
        Assert.Equal([CatToolBox.App.Messages.AppPage.Meeting, CatToolBox.App.Messages.AppPage.Photos], pages);
        GC.KeepAlive(recipient);
    }

    [Fact]
    public void Weather_is_exposed_for_the_card() =>
        Assert.Equal(CatToolBox.App.ViewModels.WeatherCardState.NoPlace, _sut.Weather.State);

    [Fact]
    public async Task Alert_count_is_the_number_of_caught_matches()
    {
        _apify.Store.AddMatch(new ApifyPost { Id = "a", Owner = "o", Caption = "c" });
        _apify.Store.AddMatch(new ApifyPost { Id = "b", Owner = "o", Caption = "c" });

        await _sut.ReloadAsync();

        Assert.Equal(2, _sut.AlertCount);
    }
}

public sealed class CatPicturesTests
{
    [Fact]
    public void Every_breed_has_a_picture_for_every_mood()
    {
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "CatToolBox.App", "Assets", "Cat"));
        foreach (var breed in Enum.GetValues<Core.Abstractions.CatBreed>())
            foreach (var mood in Enum.GetValues<CatMood>())
                Assert.True(File.Exists(Path.Combine(folder, $"{breed}-{mood}.png".ToLowerInvariant())), $"missing {breed}-{mood}");
    }
}
