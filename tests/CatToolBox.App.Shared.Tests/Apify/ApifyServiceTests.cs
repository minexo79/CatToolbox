using System.Net;
using System.Net.Http;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Tests.Apify;

[Collection("Translator")]
public sealed class ApifyServiceTests : IDisposable
{
    private readonly ApifyHarness _h = new();

    public ApifyServiceTests() => Translator.Instance.UseLoader(TestDictionaries.Load);

    public void Dispose()
    {
        Translator.Instance.UseLoader(null);
        _h.Dispose();
    }

    [Theory]
    [InlineData("file:///c:/x.exe")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("calc")]
    [InlineData(null)]
    public void Apify_only_web_addresses_are_opened(string? url)
    {
        var started = new List<string>();

        new UrlOpener(started.Add).Open(url);

        Assert.Empty(started);
    }

    [Fact]
    public void Apify_https_address_is_opened()
    {
        var started = new List<string>();

        new UrlOpener(started.Add).Open("https://www.instagram.com/p/a/");

        Assert.Equal(["https://www.instagram.com/p/a/"], started);
    }

    [Fact]
    public async Task Apify_first_sync_shows_one_summary_that_opens_the_page()
    {
        _h.AddPost("1");
        _h.AddPost("2");

        await _h.Coordinator.RunAsync();

        var toast = Assert.Single(_h.Toast.Shown);
        Assert.Contains("Apify.Notify.FirstSyncText", toast.Message);
        toast.Click();
        Assert.Equal(1, _h.PageShown);
    }

    [Fact]
    public async Task Apify_one_new_post_uses_the_template_and_opens_the_post()
    {
        await _h.Coordinator.RunAsync();
        _h.AddPost("9");

        await _h.Coordinator.RunAsync();

        var toast = Assert.Single(_h.Toast.Shown);
        // the history is still empty after a run without posts, so this is the first sync
        Assert.Contains("Apify.Notify.FirstSyncText", toast.Message);

        _h.AddPost("10");
        await _h.Coordinator.RunAsync();
        var single = _h.Toast.Shown[1];
        Assert.Equal("@club｜photo", single.Title);
        single.Click();
        Assert.Equal(["https://example.com/10"], _h.Opened);
    }

    [Fact]
    public async Task Apify_many_new_posts_list_up_to_five_accounts_and_open_the_page()
    {
        _h.AddPost("0");
        await _h.Coordinator.RunAsync();
        for (var i = 1; i <= 7; i++)
            _h.AddPost($"{i}", owner: i == 7 ? "a1" : $"a{i}");

        await _h.Coordinator.RunAsync();

        var toast = _h.Toast.Shown[1];
        Assert.Contains("Apify.Notify.ManyTitle", toast.Title);
        Assert.Contains("7", toast.Title);
        Assert.Equal(5, toast.Message.Split('@').Length - 1);
        toast.Click();
        Assert.Equal(1, _h.PageShown);
    }

    [Fact]
    public async Task Apify_no_toast_when_off_or_nothing_new_but_the_test_toast_still_works()
    {
        _h.Settings.Update(_h.Settings.Current with { NotificationsEnabled = false });
        _h.AddPost("1");
        await _h.Coordinator.RunAsync();
        await _h.Coordinator.RunAsync();
        Assert.Empty(_h.Toast.Shown);

        _h.Notifier.SendTest();

        Assert.Single(_h.Toast.Shown);
    }

    [Theory]
    [InlineData("Apify.Status.ApifyError")]
    [InlineData("Apify.Status.NetworkError")]
    [InlineData("Apify.Status.Timeout")]
    [InlineData("Apify.Status.CheckFailed")]
    public async Task Apify_failures_show_a_status(string key)
    {
        _h.Client.Failure = key switch
        {
            "Apify.Status.ApifyError" => new ApifyException(HttpStatusCode.Unauthorized, "nope"),
            "Apify.Status.NetworkError" => new HttpRequestException("down"),
            "Apify.Status.Timeout" => new TaskCanceledException(),
            _ => new InvalidOperationException("x"),
        };

        await _h.Coordinator.RunAsync();

        Assert.Equal(key, _h.Coordinator.Status);
        Assert.NotEmpty(_h.Logger.Lines);
        Assert.Null(_h.Coordinator.LastCheck);
    }

    [Fact]
    public async Task Apify_success_statuses()
    {
        await _h.Coordinator.RunAsync();
        Assert.Equal("Apify.Status.NoNew", _h.Coordinator.Status);

        _h.AddPost("1");
        await _h.Coordinator.RunAsync();

        Assert.StartsWith("Apify.Status.Found", _h.Coordinator.Status);
        Assert.Equal(_h.Clock.GetLocalNow(), _h.Coordinator.LastCheck);
    }

    [Fact]
    public async Task Apify_missing_setting_is_named_in_the_status()
    {
        using var h = new ApifyHarness(complete: false);

        await h.Coordinator.RunAsync();

        Assert.StartsWith("Apify.Status.Incomplete", h.Coordinator.Status);
        Assert.Contains("Apify.Field.Token", h.Coordinator.Status);
    }

    [Fact]
    public async Task Apify_a_second_run_while_checking_is_ignored()
    {
        _h.Client.Gate = new TaskCompletionSource();
        var first = _h.Coordinator.RunAsync();

        await _h.Coordinator.RunAsync();

        Assert.True(_h.Coordinator.IsChecking);
        Assert.Equal("Apify.Status.Checking", _h.Coordinator.Status);
        _h.Client.Gate.SetResult();
        await first;
        Assert.Equal(1, _h.Client.Calls);
        Assert.False(_h.Coordinator.IsChecking);
    }

    [Fact]
    public async Task Apify_log_holds_neither_token_nor_post_text()
    {
        _h.AddPost("1");

        await _h.Coordinator.RunAsync();

        var everything = string.Join('\n', _h.Logger.Lines);
        Assert.DoesNotContain("secret-token", everything);
        Assert.DoesNotContain("SECRETCAPTION", everything);
    }

    [Fact]
    public void Apify_scheduler_runs_every_interval_and_stops()
    {
        Assert.True(_h.Scheduler.Start());
        Assert.Equal(_h.Clock.GetLocalNow().AddMinutes(30), _h.Scheduler.NextCheckAt);
        Assert.Equal(0, _h.Client.Calls);

        _h.Clock.Advance(TimeSpan.FromMinutes(30));
        _h.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(2, _h.Client.Calls);

        _h.Scheduler.Stop();
        _h.Clock.Advance(TimeSpan.FromMinutes(90));
        Assert.Equal(2, _h.Client.Calls);
        Assert.False(_h.Scheduler.IsRunning);
        Assert.Null(_h.Scheduler.NextCheckAt);
    }

    [Fact]
    public void Apify_changing_the_interval_reschedules()
    {
        _h.Scheduler.Start();

        _h.Settings.Update(_h.Settings.Current with { PollIntervalMinutes = 10 });
        _h.Clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(1, _h.Client.Calls);
    }

    [Fact]
    public void Apify_scheduler_does_not_start_while_a_setting_is_missing()
    {
        using var h = new ApifyHarness(complete: false);

        Assert.False(h.Scheduler.Start());

        Assert.False(h.Scheduler.IsRunning);
        Assert.StartsWith("Apify.Status.Incomplete", h.Coordinator.Status);
    }
}
