using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Updates;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Updates;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;

namespace CatToolBox.App.Tests;

/// <summary>A release source that answers what the test says and counts how often it was asked.</summary>
internal sealed class ScriptedRelease(Func<ReleaseInfo?>? answer = null) : IReleaseSource
{
    public Func<ReleaseInfo?> Answer { get; set; } = answer ?? (() => null);
    public int Calls;

    public Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref Calls);
        return Task.FromResult(Answer());
    }
}

/// <summary>A source with nothing published.</summary>
internal sealed class NoRelease : IReleaseSource
{
    public Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct) => Task.FromResult<ReleaseInfo?>(null);
}

[Collection("Translator")]
public sealed class UpdateNotifierTests : IDisposable
{
    private sealed class Toast : IToastService
    {
        public List<(string Title, string Text, Action OnClick)> Shown { get; } = [];
        public void Show(string title, string message, Action onClick, string? imageUrl = null) => Shown.Add((title, message, onClick));
    }

    private static readonly ReleaseInfo Newer = new("v0.3.2", "https://github.com/minexo79/CatToolbox/releases/tag/v0.3.2");

    private readonly TempRoot _root = new();
    private readonly JsonSettingsService _settings;
    private readonly ScriptedRelease _source = new();
    private readonly Toast _toast = new();
    private readonly List<string> _opened = [];
    private readonly UpdateNotifier _sut;

    public UpdateNotifierTests()
    {
        _settings = new JsonSettingsService(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
        _sut = new UpdateNotifier(new UpdateCheckService(_source, "0.3.0"), _toast, new UrlOpener(_opened.Add), _settings, NullLogger<UpdateNotifier>.Instance);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task A_newer_release_gives_one_notification_that_opens_its_page()
    {
        _source.Answer = () => Newer;
        await _sut.CheckAsync();
        var shown = Assert.Single(_toast.Shown);
        Assert.Equal(Translator.Instance.Get("Update.Notify.Title", "v0.3.2"), shown.Title);
        shown.OnClick();
        Assert.Equal([Newer.Url], _opened);
    }

    [Fact]
    public async Task The_same_release_is_announced_once_even_after_a_restart()
    {
        _source.Answer = () => Newer;
        await _sut.CheckAsync();
        await _sut.CheckAsync();
        Assert.Single(_toast.Shown);
        Assert.Equal("v0.3.2", _settings.Current.LastNotifiedUpdate);

        var restarted = new UpdateNotifier(new UpdateCheckService(_source, "0.3.0"), _toast, new UrlOpener(_opened.Add), _settings, NullLogger<UpdateNotifier>.Instance);
        await restarted.CheckAsync();
        Assert.Single(_toast.Shown);
    }

    [Fact]
    public async Task A_later_release_is_announced_again()
    {
        _source.Answer = () => Newer;
        await _sut.CheckAsync();
        _source.Answer = () => new ReleaseInfo("v0.4.0", "https://github.com/minexo79/CatToolbox/releases/tag/v0.4.0");
        await _sut.CheckAsync();
        Assert.Equal(2, _toast.Shown.Count);
    }

    [Fact]
    public async Task Switched_off_it_does_not_even_ask()
    {
        _settings.Update(_settings.Current with { CheckForUpdates = false });
        _source.Answer = () => Newer;
        await _sut.CheckAsync();
        Assert.Equal(0, _source.Calls);
        Assert.Empty(_toast.Shown);
    }

    [Fact]
    public async Task Up_to_date_or_nothing_published_says_nothing()
    {
        await _sut.CheckAsync();                                        // nothing published
        _source.Answer = () => new ReleaseInfo("v0.3.0", Newer.Url);    // the same version
        await _sut.CheckAsync();
        Assert.Empty(_toast.Shown);
    }

    [Fact]
    public async Task A_failed_check_says_nothing_and_is_tried_again_next_time()
    {
        _source.Answer = () => throw new ReleaseSourceException("offline");
        await _sut.CheckAsync();
        Assert.Empty(_toast.Shown);
        Assert.Equal("", _settings.Current.LastNotifiedUpdate);

        _source.Answer = () => Newer;
        await _sut.CheckAsync();
        Assert.Single(_toast.Shown);
    }
}

public sealed class UpdateSchedulerTests
{
    [Fact]
    public async Task It_checks_after_the_first_delay_and_then_once_a_day()
    {
        var source = new ScriptedRelease();
        var time = new FakeTimeProvider();
        using var root = new TempRoot();
        var settings = new JsonSettingsService(root.Paths, time, NullLogger<JsonSettingsService>.Instance);
        var notifier = new UpdateNotifier(new UpdateCheckService(source, "0.3.0"), new NoToast(), new UrlOpener(_ => { }), settings, NullLogger<UpdateNotifier>.Instance);
        var sut = new UpdateScheduler(notifier, time);
        using var cts = new CancellationTokenSource();
        var run = sut.RunAsync(cts.Token);

        time.Advance(UpdateScheduler.FirstDelay - TimeSpan.FromSeconds(1));
        await Task.Delay(50);
        Assert.Equal(0, source.Calls);

        time.Advance(TimeSpan.FromSeconds(1));
        await WaitFor(() => source.Calls >= 1);
        // The next day's timer is set a moment after the check returns, so a single Advance can come too early (it did, on CI):
        // advance a day at a time until the check happens. It must not happen before the first day has passed.
        var before = source.Calls;
        for (var i = 0; i < 200 && source.Calls == before; i++)
        {
            time.Advance(UpdateScheduler.Interval);
            await Task.Delay(10);
        }
        Assert.True(source.Calls > before);

        cts.Cancel();
        await run;
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    private sealed class NoToast : IToastService
    {
        public void Show(string title, string message, Action onClick, string? imageUrl = null) { }
    }
}

[Collection("Translator")]
public sealed class AboutUpdateTests
{
    private static string T(string key, params object[] args) => Translator.Instance.Get(key, args);

    private static (AboutViewModel Vm, List<string> Opened) Create(ScriptedRelease source)
    {
        var opened = new List<string>();
        return (new AboutViewModel(new UpdateCheckService(source, "0.3.0"), new UrlOpener(opened.Add)), opened);
    }

    [Fact]
    public async Task A_newer_release_is_shown_and_Download_opens_its_page()
    {
        var release = new ReleaseInfo("v0.3.2", "https://github.com/minexo79/CatToolbox/releases/tag/v0.3.2");
        var (vm, opened) = Create(new ScriptedRelease(() => release));
        Assert.False(vm.CanDownload);
        await vm.CheckCommand.ExecuteAsync(null);
        Assert.Equal(T("Update.State.Available", "v0.3.2"), vm.UpdateText);
        Assert.True(vm.CanDownload);
        Assert.False(vm.IsChecking);
        vm.DownloadCommand.Execute(null);
        Assert.Equal([release.Url], opened);
    }

    [Fact]
    public async Task Up_to_date_and_failed_have_their_own_messages_and_nothing_to_download()
    {
        var source = new ScriptedRelease();
        var (vm, opened) = Create(source);
        await vm.CheckCommand.ExecuteAsync(null);
        Assert.Equal(T("Update.State.UpToDate", ""), vm.UpdateText);
        Assert.False(vm.CanDownload);

        source.Answer = () => throw new ReleaseSourceException("offline");
        await vm.CheckCommand.ExecuteAsync(null);
        Assert.Equal(T("Update.State.Failed", ""), vm.UpdateText);
        vm.DownloadCommand.Execute(null);
        Assert.Empty(opened);
    }

    [Fact]
    public async Task A_second_check_clears_a_found_release_that_is_no_longer_newer()
    {
        var source = new ScriptedRelease(() => new ReleaseInfo("v0.3.2", "https://github.com/minexo79/CatToolbox/releases/tag/v0.3.2"));
        var (vm, _) = Create(source);
        await vm.CheckCommand.ExecuteAsync(null);
        Assert.True(vm.CanDownload);
        source.Answer = () => null;
        await vm.CheckCommand.ExecuteAsync(null);
        Assert.False(vm.CanDownload);
    }
}
