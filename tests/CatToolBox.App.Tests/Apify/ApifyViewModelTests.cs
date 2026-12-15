using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Tests.Apify;

[Collection("Translator")]
public sealed class ApifyViewModelTests : IDisposable
{
    private readonly ApifyHarness _h = new();
    private readonly List<string> _folders = [];

    public ApifyViewModelTests() => Translator.Instance.UseLoader(TestDictionaries.Load);

    public void Dispose()
    {
        Translator.Instance.UseLoader(null);
        _h.Dispose();
    }

    private sealed class RecordingFolders(List<string> folders) : IFolderOpener
    {
        public void Open(string folder) => folders.Add(folder);
    }

    private sealed class RecordingUrls(List<string?> opened) : IUrlOpener
    {
        public void Open(string? url) => opened.Add(url);
    }

    private ApifySettingsViewModel SettingsVm(ApifyHarness h) =>
        new(h.Settings, h.Store, h.Notifier, h.Log, new RecordingFolders(_folders), h.Paths);

    private MatchesViewModel MatchesVm(ApifyHarness h) =>
        new(h.Store, h.Coordinator, h.Scheduler, new RecordingUrls(h.Opened), h.Log, new ImmediateDispatcher());

    [Fact]
    public void Apify_loading_the_screen_writes_nothing()
    {
        var writes = 0;
        _h.Settings.Changed += (_, _) => writes++;

        var sut = SettingsVm(_h);

        Assert.Equal(0, writes);
        Assert.True(sut.HasToken);
        Assert.Equal("task", sut.SourceId);
    }

    [Fact]
    public void Apify_a_change_is_saved_at_once_and_shows_the_corrected_value()
    {
        var sut = SettingsVm(_h);

        sut.PollIntervalMinutes = 1;
        sut.RunsToCheck = 99;
        sut.KeywordsText = "  photo \r\n\r\nphoto\n video ";
        sut.SourceKind = ApifySourceKind.Actor;

        Assert.Equal(5, sut.PollIntervalMinutes);
        Assert.Equal(20, sut.RunsToCheck);
        Assert.Equal(["photo", "video"], _h.Settings.Current.Keywords);
        Assert.Equal($"photo{Environment.NewLine}video", sut.KeywordsText);
        Assert.Equal(ApifySourceKind.Actor, _h.Settings.Current.SourceKind);
        Assert.Equal(5, _h.Settings.Current.PollIntervalMinutes);
    }

    [Fact]
    public void Apify_a_blank_token_does_not_clear_the_stored_one()
    {
        var sut = SettingsVm(_h);

        sut.SaveToken("");
        Assert.Equal("secret-token", _h.Settings.Token);

        sut.SaveToken(" new-token ");
        Assert.Equal("new-token", _h.Settings.Token);
    }

    [Fact]
    public void Apify_default_templates_follow_the_language_and_custom_ones_stay()
    {
        Translator.Instance.SetLanguage("zh-TW");
        var sut = SettingsVm(_h);
        sut.BodyTemplate = "mine {content}";

        Translator.Instance.SetLanguage("en");

        Assert.Equal(ApifySettings.DefaultNotificationTitleEn, sut.TitleTemplate);
        Assert.Equal("mine {content}", sut.BodyTemplate);
    }

    [Fact]
    public async Task Apify_new_matches_appear_in_the_list()
    {
        var sut = MatchesVm(_h);
        _h.AddPost("1");

        await sut.CheckNowCommand.ExecuteAsync(null);

        var row = Assert.Single(sut.Items);
        Assert.Equal("@club", row.OwnerDisplay);
        sut.OpenCommand.Execute(row);
        Assert.Equal(["https://example.com/1"], _h.Opened);
        Assert.Contains("Apify.Status.LastCheck", sut.LastCheckText);
    }

    [Fact]
    public async Task Apify_clearing_the_list_empties_and_saves_it_but_keeps_seen_posts()
    {
        var sut = MatchesVm(_h);
        _h.AddPost("1");
        await sut.CheckNowCommand.ExecuteAsync(null);

        sut.ClearCommand.Execute(null);

        Assert.Empty(sut.Items);
        Assert.Empty(_h.Store.Matches);
        Assert.False(_h.Store.MarkSeen("1"));
        Assert.False(sut.ClearCommand.CanExecute(null));
    }

    [Fact]
    public async Task Apify_switching_language_relabels_without_rebuilding_the_list()
    {
        _h.AddPost("1", owner: "");
        var sut = MatchesVm(_h);
        await sut.CheckNowCommand.ExecuteAsync(null);
        var row = sut.Items[0];
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var rowChanged = new List<string?>();
        row.PropertyChanged += (_, e) => rowChanged.Add(e.PropertyName);

        Translator.Instance.SetLanguage("en");

        Assert.Same(row, sut.Items[0]);
        Assert.Contains("", changed);
        Assert.Contains(nameof(MatchRow.OwnerDisplay), rowChanged);
    }

    [Fact]
    public void Apify_the_polling_button_starts_and_stops_the_schedule()
    {
        var sut = MatchesVm(_h);
        Assert.Equal("Apify.Status.AutoOff", sut.NextCheckText);

        sut.TogglePollingCommand.Execute(null);
        Assert.Equal("Apify.Button.StopPolling", sut.PollingButtonText);
        Assert.StartsWith("Apify.Status.NextCheck", sut.NextCheckText);

        sut.TogglePollingCommand.Execute(null);
        Assert.False(_h.Scheduler.IsRunning);
    }

    [Fact]
    public void Apify_launch_starts_the_schedule_and_checks_once_when_configured()
    {
        _h.Scheduler.Launch();

        Assert.True(_h.Scheduler.IsRunning);
        Assert.Equal(1, _h.Client.Calls);
    }

    [Fact]
    public void Apify_launch_without_auto_start_or_settings_does_not_check()
    {
        _h.Settings.Update(_h.Settings.Current with { AutoStartPolling = false });
        _h.Scheduler.Launch();
        using var empty = new ApifyHarness(complete: false);
        empty.Scheduler.Launch();

        Assert.False(_h.Scheduler.IsRunning);
        Assert.False(empty.Scheduler.IsRunning);
        Assert.Equal(0, _h.Client.Calls + empty.Client.Calls);
        Assert.StartsWith("Apify.Status.Incomplete", empty.Coordinator.Status);
    }

    [Fact]
    public void Apify_open_folder_opens_the_apify_folder()
    {
        SettingsVm(_h).OpenFolderCommand.Execute(null);

        Assert.Equal([_h.Paths.ApifyDirectory], _folders);
    }
}
