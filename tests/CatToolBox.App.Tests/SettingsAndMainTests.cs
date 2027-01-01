using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.App.Messages;
using CatToolBox.App.Tests.Apify;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Desktop;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;

namespace CatToolBox.App.Tests;

[Collection("Translator")]
public sealed class SettingsViewModelTests : IAsyncLifetime
{
    private AppFixture _f = null!;
    private readonly TempRoot _root = new();
    private JsonSettingsService _settings = null!;
    private SettingsViewModel _sut = null!;

    public async Task InitializeAsync()
    {
        _f = await AppFixture.CreateAsync();
        _settings = new JsonSettingsService(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
        _sut = new SettingsViewModel(_settings);
        _sut.Load();
    }

    [Fact]
    public void Terminal_text_sizes_are_saved_at_once_and_kept_in_range()
    {
        _sut.MonitorFontSize = 20;
        _sut.ConsoleFontSize = 500;

        Assert.Equal(20, _settings.Current.Terminals.MonitorFontSize);
        Assert.Equal(40, _settings.Current.Terminals.ConsoleFontSize);
        Assert.Equal(40, _sut.ConsoleFontSize);

        var fresh = new SettingsViewModel(_settings);
        fresh.Load();
        Assert.Equal(20, fresh.MonitorFontSize);
    }

    [Fact]
    public void Update_checking_is_on_by_default_saved_at_once_and_keeps_what_was_announced()
    {
        Assert.True(_sut.CheckForUpdates);
        _settings.Update(_settings.Current with { LastNotifiedUpdate = "v0.3.2" });
        _sut.CheckForUpdates = false;
        Assert.False(_settings.Current.CheckForUpdates);
        Assert.Equal("v0.3.2", _settings.Current.LastNotifiedUpdate);   // saving another setting must not make it announce again
    }

    [Fact]
    public void The_floating_button_is_off_by_default_and_saved_at_once()
    {
        Assert.False(_sut.ShowFloatingButton);

        _sut.ShowFloatingButton = true;

        Assert.True(_settings.Current.ShowFloatingButton);
    }

    [Fact]
    public void The_floating_button_position_survives_other_changes_and_a_restart()
    {
        var position = new FloatingPosition(@"\\.\DISPLAY2", ScreenEdge.Top, 0.25);
        _settings.Update(_settings.Current with { FloatingButtonPosition = position });

        _sut.ToastSeconds = 9;
        var reloaded = new JsonSettingsService(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);

        Assert.Equal(position, reloaded.Current.FloatingButtonPosition);
    }

    public async Task DisposeAsync()
    {
        await _f.DisposeAsync();
        _root.Dispose();
    }

    [Fact]
    public void TC_APP_SET_01_Every_change_is_saved_at_once_and_out_of_range_values_are_corrected()
    {
        _sut.ToastSeconds = 9999;

        Assert.Equal(60, _settings.Current.ToastSeconds);
        Assert.Equal(60, _sut.ToastSeconds);
    }

    [Fact]
    public void Apify_settings_survive_a_change_to_a_general_setting()
    {
        _settings.Update(_settings.Current with { Apify = _settings.Current.Apify with { SourceId = "keep-me" } });

        _sut.ToastSeconds = 9;

        Assert.Equal("keep-me", _settings.Current.Apify.SourceId);
    }
}

public sealed class MainViewModelTests : IAsyncLifetime
{
    private readonly ApifyHarness _apify = new(complete: false);
    private readonly Photos.PhotoHarness _photos = new();
    private AppFixture _f = null!;
    private readonly TempRoot _root = new();
    private readonly MeetingHarness _meeting = new();
    private MainViewModel _sut = null!;

    public async Task InitializeAsync()
    {
        _f = await AppFixture.CreateAsync();
        var settings = new SettingsViewModel(
            new JsonSettingsService(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance));
        _sut = new MainViewModel(_apify.CreateHome(_f.Todos, _f.Messenger), _f.List, _f.CategoriesVm, _f.SourcesVm, settings, _apify.CreateMatches(), _apify.CreateAlertSettings(), _apify.Riserbot.CreatePage(_f.Messenger), _apify.Riserbot.CreateSettings(), new Terminals.TerminalHarness().NewMonitor(), new Terminals.TerminalHarness().NewConsole(new Terminals.FakeLoginPrompt()), _apify.CreateLogPage(), _f.Catalog, _f.SourceCatalog, _f.Messenger, _f.Ui, new CatToolBox.App.ViewModels.AboutViewModel(new CatToolBox.Core.Updates.UpdateCheckService(new NoRelease(), "0.3.0"), new CatToolBox.App.Apify.UrlOpener(_ => { })),
            new CatToolBox.App.ViewModels.Meetings.MeetingSettingsViewModel(_meeting.Settings, _meeting.Secrets, _meeting.Llms, _meeting.Models, _meeting.Session, _f.Ui, NSubstitute.Substitute.For<CatToolBox.App.Apify.IFolderOpener>()),
            new CatToolBox.App.ViewModels.Meetings.MeetingPageViewModel(_meeting.Session, _meeting.Models, _f.Ui, NSubstitute.Substitute.For<CatToolBox.App.Apify.IFolderOpener>(), _meeting.Paths, _meeting.Settings, _meeting.Llms, NSubstitute.Substitute.For<CatToolBox.Core.Meetings.IAudioMonitor>()),
            _photos.Page(), new CatToolBox.App.ViewModels.Photos.PhotoSettingsViewModel(_photos.Settings, NSubstitute.Substitute.For<CatToolBox.App.Services.IFolderPicker>()), _apify.Riserbot.CreateWeather());
    }

    public async Task DisposeAsync()
    {
        await _f.DisposeAsync();
        _root.Dispose();
        _apify.Dispose();
        _meeting.Dispose();
        _photos.Dispose();
    }

    [Fact]
    public void Apify_alerts_and_the_log_have_their_own_pages()
    {
        _sut.CurrentPage = AppPage.Apify;
        Assert.Same(_sut.Alerts, _sut.CurrentViewModel);

        _sut.CurrentPage = AppPage.Log;
        Assert.Same(_sut.Log, _sut.CurrentViewModel);
    }

    [Fact]
    public void Apify_settings_are_part_of_the_settings_page()
    {
        _sut.CurrentPage = AppPage.Settings;

        var page = Assert.IsType<SettingsPageViewModel>(_sut.CurrentViewModel);
        Assert.Same(_sut.Settings, page.General);
        Assert.NotNull(page.Alerts);
    }

    [Fact]
    public void TC_APP_MAIN_01_Navigation_switches_the_current_view_model()
    {
        Assert.Same(_sut.Home, _sut.CurrentViewModel);

        _sut.CurrentPage = AppPage.Todos;
        var page = Assert.IsType<CatToolBox.App.ViewModels.TodoPageViewModel>(_sut.CurrentViewModel);
        Assert.Same(_f.List, page.Todos);
        Assert.Same(_f.CategoriesVm, page.Classification.Categories);
        Assert.Same(_f.SourcesVm, page.Classification.Sources);

        _sut.CurrentPage = AppPage.Settings;
        Assert.Same(_sut.SettingsPage, _sut.CurrentViewModel);
    }

    [Fact]
    public void The_status_bar_follows_the_tab_of_the_todo_page()
    {
        _sut.CurrentPage = AppPage.Todos;
        var todos = _sut.StatusBar.Message;

        _sut.TodoPage.SelectedTab = 1;
        Assert.Equal(CatToolBox.App.Localization.Translator.Instance.Get("Status.Categories", _f.Catalog.Items.Count, _f.SourceCatalog.Items.Count), _sut.StatusBar.Message);

        _sut.TodoPage.SelectedTab = 0;
        Assert.Equal(todos, _sut.StatusBar.Message);
    }

    [Fact]
    public void A_request_for_the_todo_page_opens_the_list_tab()
    {
        _sut.TodoPage.SelectedTab = 1;

        _f.Messenger.Send(new NavigateRequest(AppPage.Todos));

        Assert.Equal(0, _sut.TodoPage.SelectedTab);
    }

    [Fact]
    public void The_settings_page_stays_on_the_tab_it_was_left_on()
    {
        Assert.Equal(SettingsPageViewModel.GeneralTab, _sut.SettingsPage.SelectedTab);

        _sut.CurrentPage = AppPage.Settings;
        _sut.SettingsPage.SelectedTab = SettingsPageViewModel.RiserbotTab;
        _sut.CurrentPage = AppPage.Home;
        _sut.CurrentPage = AppPage.Settings;

        var page = Assert.IsType<SettingsPageViewModel>(_sut.CurrentViewModel);
        Assert.Equal(SettingsPageViewModel.RiserbotTab, page.SelectedTab);
    }

    [Fact]
    public async Task A_request_for_one_todo_opens_its_details_even_when_the_filters_would_hide_it()
    {
        await _f.Todos.CreateAsync(new(Title: "other"));
        var wanted = await _f.Todos.CreateAsync(new(Title: "call the vet"));
        _f.List.SearchText = "nothing matches this";
        _f.List.SelectedView = CatToolBox.Core.Enums.TodoView.Done;
        _f.List.PriorityFilter = CatToolBox.Core.Enums.Priority.Low;
        _f.List.CategoryFilter = _f.List.CategoryFilters[1];
        await _f.List.WhenIdle;
        _sut.TodoPage.SelectedTab = 1;

        _f.Messenger.Send(new NavigateRequest(AppPage.Todos, wanted.Id));
        await _f.List.WhenIdle;

        Assert.Equal(AppPage.Todos, _sut.CurrentPage);
        Assert.Equal(0, _sut.TodoPage.SelectedTab);
        Assert.Equal(wanted.Id, _f.List.Selected?.Id);
        Assert.True(_f.List.Editor.IsOpen);
        Assert.Equal("call the vet", _f.List.Editor.Title);
    }

    [Fact]
    public async Task A_request_for_a_todo_that_is_gone_shows_the_list_with_nothing_open()
    {
        await _f.Todos.CreateAsync(new(Title: "other"));

        _f.Messenger.Send(new NavigateRequest(AppPage.Todos, Guid.NewGuid()));
        await _f.List.WhenIdle;

        Assert.Equal(AppPage.Todos, _sut.CurrentPage);
        Assert.Null(_f.List.Selected);
        Assert.Single(_f.List.Items);
    }

    [Fact]
    public void Coming_back_to_the_home_page_shows_the_alerts_as_they_are_now()
    {
        _apify.Store.AddMatch(new CatToolBox.Core.Apify.ApifyPost { Id = "a" });
        _sut.CurrentPage = AppPage.Apify;
        _sut.CurrentPage = AppPage.Home;
        Assert.Single(_sut.Home.Alerts);

        _sut.CurrentPage = AppPage.Apify;
        _sut.Alerts.ClearCommand.Execute(null);
        _apify.Store.ClearMatches();
        _sut.CurrentPage = AppPage.Home;

        Assert.Empty(_sut.Home.Alerts);
    }

    [Fact]
    public void TC_APP_MAIN_02_NavigateRequest_switches_to_the_requested_page()
    {
        _f.Messenger.Send(new NavigateRequest(AppPage.Settings));

        Assert.Equal(AppPage.Settings, _sut.CurrentPage);
    }

    [Fact]
    public void The_terminal_pages_show_their_own_view_models()
    {
        _f.Messenger.Send(new NavigateRequest(AppPage.SerialMonitor));
        Assert.Same(_sut.SerialMonitor, _sut.CurrentViewModel);

        _f.Messenger.Send(new NavigateRequest(AppPage.TextConsole));
        Assert.Same(_sut.TextConsole, _sut.CurrentViewModel);
    }

    [Fact]
    public async Task Initialize_loads_categories_todos_and_settings()
    {
        await _f.Todos.CreateAsync(new(Title: "t"));

        await _sut.InitializeAsync();

        Assert.NotEmpty(_f.Catalog.Items);
        Assert.Single(_f.List.Items);
    }
}
