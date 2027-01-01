using Google.Apis.Calendar.v3.Data;
using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Calendar;
using CatToolBox.Infrastructure.Calendar;
using CatToolBox.Infrastructure.Settings;

namespace CatToolBox.Infrastructure.Tests.Calendar;

public sealed class CalendarStorageTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "cattoolbox-cal-" + Guid.NewGuid().ToString("N")));

    public CalendarStorageTests() => _paths.EnsureCreated();
    public void Dispose() => Directory.Delete(_paths.Root, recursive: true);

    private DpapiSecretStore Secrets() => new(_paths, NullLogger<DpapiSecretStore>.Instance);
    private JsonSettingsService Settings() => new(_paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);

    [Fact]
    public void The_cache_round_trips_under_calendar_events_json()
    {
        var cache = new CalendarCache(_paths, TimeProvider.System, NullLogger<CalendarCache>.Instance);
        Assert.Null(cache.Load());
        var when = DateTimeOffset.Now;
        cache.Save(new(when, new() { ["google"] = [new("週會", 1, 2, "google", false)] }));
        Assert.True(File.Exists(Path.Combine(_paths.Root, "calendar", "events.json")));
        var loaded = new CalendarCache(_paths, TimeProvider.System, NullLogger<CalendarCache>.Instance).Load()!;
        Assert.Equal(when, loaded.LastSuccess);
        Assert.Equal(new CalendarEvent("週會", 1, 2, "google", false), loaded.Events["google"].Single());
    }

    [Fact]
    public void A_cache_file_without_events_counts_as_no_cache()
    {
        Directory.CreateDirectory(Path.Combine(_paths.Root, "calendar"));
        File.WriteAllText(Path.Combine(_paths.Root, "calendar", "events.json"), "{}");
        Assert.Null(new CalendarCache(_paths, TimeProvider.System, NullLogger<CalendarCache>.Instance).Load());
    }

    [Fact]
    public void A_secret_is_encrypted_on_disk_and_empty_deletes_it()
    {
        Secrets().Set("google-client-secret", "GOCSPX-plain");
        var file = Directory.GetFiles(_paths.SecretsDirectory).Single();
        Assert.DoesNotContain("GOCSPX", File.ReadAllText(file));
        Assert.Equal("GOCSPX-plain", Secrets().Get("google-client-secret"));
        Secrets().Set("google-client-secret", "");
        Assert.Empty(Directory.GetFiles(_paths.SecretsDirectory));
        Assert.Equal("", Secrets().Get("google-client-secret"));
    }

    [Fact]
    public void An_undecryptable_secret_reads_as_empty()
    {
        File.WriteAllText(Path.Combine(_paths.SecretsDirectory, "x"), "not base64!");
        Assert.Equal("", Secrets().Get("x"));
    }

    [Fact]
    public async Task The_google_token_store_is_encrypted()
    {
        var store = new DpapiDataStore(Secrets());
        await store.StoreAsync("user", new Google.Apis.Auth.OAuth2.Responses.TokenResponse { RefreshToken = "1//refresh" });
        Assert.DoesNotContain(Directory.GetFiles(_paths.SecretsDirectory), f => File.ReadAllText(f).Contains("refresh"));
        Assert.Equal("1//refresh", (await store.GetAsync<Google.Apis.Auth.OAuth2.Responses.TokenResponse>("user")).RefreshToken);
        await store.DeleteAsync<Google.Apis.Auth.OAuth2.Responses.TokenResponse>("user");
        Assert.Null(await store.GetAsync<Google.Apis.Auth.OAuth2.Responses.TokenResponse>("user"));
    }

    [Fact]
    public void Calendar_settings_only_accept_the_offered_intervals()
    {
        var s = Settings();
        Assert.Equal(5, s.Current.Calendar.SyncIntervalMinutes);
        s.Update(s.Current with { Calendar = s.Current.Calendar with { SyncIntervalMinutes = 7, GoogleClientId = "  id  " } });
        Assert.Equal(5, s.Current.Calendar.SyncIntervalMinutes);
        Assert.Equal("id", s.Current.Calendar.GoogleClientId);
    }

    [Fact]
    public async Task Google_without_an_account_is_not_linked()
    {
        var source = new GoogleCalendarSource(Settings(), Secrets());
        Assert.Equal(CalendarLink.NotLinked, source.Link);
        await source.DisconnectAsync();
    }

    [Fact]
    public async Task Google_with_an_account_but_no_token_needs_a_login()
    {
        var secrets = Secrets();
        secrets.Set("google-account", "me@example.com");
        secrets.Set("google-client-secret", "s");
        var settings = Settings();
        settings.Update(settings.Current with { Calendar = settings.Current.Calendar with { GoogleClientId = "id" } });
        var source = new GoogleCalendarSource(settings, secrets);
        Assert.Equal(CalendarLink.Linked, source.Link);
        await Assert.ThrowsAsync<CalendarLoginRequiredException>(() => source.FetchAsync(DateTimeOffset.Now, DateTimeOffset.Now.AddDays(7), default));
        Assert.Equal(CalendarLink.NeedsLogin, source.Link);
        Assert.Equal("me@example.com", source.Account);
    }

    [Fact]
    public async Task Outlook_with_an_account_but_an_empty_token_cache_needs_a_login_without_opening_a_browser()
    {
        var secrets = Secrets();
        secrets.Set("outlook-account", "me@example.com");
        var settings = Settings();
        settings.Update(settings.Current with { Calendar = settings.Current.Calendar with { OutlookClientId = Guid.NewGuid().ToString() } });
        var source = new OutlookCalendarSource(settings, secrets, _paths);
        Assert.Equal(CalendarLink.Linked, source.Link);
        await Assert.ThrowsAsync<CalendarLoginRequiredException>(() => source.FetchAsync(DateTimeOffset.Now, DateTimeOffset.Now.AddDays(7), default));
        Assert.Equal(CalendarLink.NeedsLogin, source.Link);
        await source.DisconnectAsync();
        Assert.Equal(CalendarLink.NotLinked, source.Link);
    }
}

public sealed class GoogleMappingTests
{
    private static readonly TimeZoneInfo Taipei = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(8), "t", "t");
    private static long Ms(string iso) => DateTimeOffset.Parse(iso).ToUnixTimeMilliseconds();

    private static Event Timed() => new()
    {
        Summary = "週會",
        Start = new EventDateTime { DateTimeDateTimeOffset = DateTimeOffset.Parse("2026-12-17T10:00:00+08:00") },
        End = new EventDateTime { DateTimeDateTimeOffset = DateTimeOffset.Parse("2026-12-17T11:00:00+08:00") },
    };

    [Fact]
    public void A_timed_event_keeps_its_instants() =>
        Assert.Equal(new CalendarEvent("週會", Ms("2026-12-17T10:00:00+08:00"), Ms("2026-12-17T11:00:00+08:00"), "google", false),
            GoogleCalendarSource.Map(Timed(), Taipei));

    [Fact]
    public void An_all_day_event_uses_local_midnights() =>
        Assert.Equal(new CalendarEvent("", Ms("2026-12-17T00:00:00+08:00"), Ms("2026-12-18T00:00:00+08:00"), "google", true),
            GoogleCalendarSource.Map(new Event { Start = new EventDateTime { Date = "2026-12-17" }, End = new EventDateTime { Date = "2026-12-18" } }, Taipei));

    [Fact]
    public void A_cancelled_event_is_left_out()
    {
        var e = Timed();
        e.Status = "cancelled";
        Assert.Null(GoogleCalendarSource.Map(e, Taipei));
    }

    [Theory]
    [InlineData(true, "declined", false)]
    [InlineData(true, "accepted", true)]
    [InlineData(false, "declined", true)]
    public void Only_my_own_refusal_leaves_an_event_out(bool self, string response, bool kept)
    {
        var e = Timed();
        e.Attendees = [new EventAttendee { Self = self, ResponseStatus = response }];
        Assert.Equal(kept, GoogleCalendarSource.Map(e, Taipei) is not null);
    }
}

public sealed class GoogleConnectErrorTests
{
    private static Google.GoogleApiException Refused(System.Net.HttpStatusCode status, string reason) => new("calendar", "message with me@example.com")
    {
        HttpStatusCode = status,
        Error = new Google.Apis.Requests.RequestError { Errors = [new Google.Apis.Requests.SingleError { Reason = reason }] },
    };

    [Theory]
    [InlineData(System.Net.HttpStatusCode.Forbidden, "accessNotConfigured", "Calendar.Error.ApiDisabled", "403 accessNotConfigured")]
    [InlineData(System.Net.HttpStatusCode.Forbidden, "insufficientPermissions", "Calendar.Error.Scopes", "403 insufficientPermissions")]
    [InlineData(System.Net.HttpStatusCode.TooManyRequests, "rateLimitExceeded", "Calendar.Error.Connect", "429 rateLimitExceeded")]
    public void A_refused_api_call_says_what_the_user_has_to_fix(System.Net.HttpStatusCode status, string reason, string key, string detail)
    {
        var error = GoogleCalendarSource.ConnectError(Refused(status, reason));
        Assert.Equal((key, detail), (error.Key, error.Detail));
    }

    [Fact]
    public void An_answer_without_a_reason_is_the_general_error()
    {
        var error = GoogleCalendarSource.ConnectError(new Google.GoogleApiException("calendar", "boom") { HttpStatusCode = System.Net.HttpStatusCode.BadGateway });
        Assert.Equal(("Calendar.Error.Connect", "502"), (error.Key, error.Detail));
    }
}

public sealed class OutlookMappingTests
{
    private static readonly TimeZoneInfo Taipei = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(8), "t", "t");
    private static long Ms(string iso) => DateTimeOffset.Parse(iso).ToUnixTimeMilliseconds();

    private static OutlookCalendarSource.GraphEvent Make(string start, string end, bool allDay = false) =>
        new("牙醫", allDay, false, new(start), new(end), null);

    [Fact]
    public void A_timed_event_is_read_as_utc() =>
        Assert.Equal(new CalendarEvent("牙醫", Ms("2026-12-17T02:00:00Z"), Ms("2026-12-17T03:00:00Z"), "outlook", false),
            OutlookCalendarSource.Map(Make("2026-12-17T02:00:00.0000000", "2026-12-17T03:00:00.0000000"), Taipei));

    [Theory]
    [InlineData("2026-12-17T00:00:00.0000000", "2026-12-18T00:00:00.0000000")]   // returned as the plain date
    [InlineData("2026-12-16T16:00:00.0000000", "2026-12-17T16:00:00.0000000")]   // returned converted from UTC+8
    [InlineData("2026-12-17T05:00:00.0000000", "2026-12-18T05:00:00.0000000")]   // returned converted from UTC-5
    public void An_all_day_event_goes_by_its_date(string start, string end) =>
        Assert.Equal(new CalendarEvent("牙醫", Ms("2026-12-17T00:00:00+08:00"), Ms("2026-12-18T00:00:00+08:00"), "outlook", true),
            OutlookCalendarSource.Map(Make(start, end, allDay: true), Taipei));

    [Fact]
    public void A_cancelled_event_is_left_out() =>
        Assert.Null(OutlookCalendarSource.Map(Make("2026-12-17T02:00:00", "2026-12-17T03:00:00") with { IsCancelled = true }, Taipei));

    [Fact]
    public void A_declined_event_is_left_out() =>
        Assert.Null(OutlookCalendarSource.Map(Make("2026-12-17T02:00:00", "2026-12-17T03:00:00") with { ResponseStatus = new("declined") }, Taipei));
}

public sealed class OutlookViewTests
{
    private sealed class Server(params (System.Net.HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
    {
        public List<(Uri Url, string Authorization, string Prefer)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var answer = answers[Requests.Count];
            Requests.Add((request.RequestUri!, request.Headers.Authorization?.ToString() ?? "",
                string.Join(",", request.Headers.TryGetValues("Prefer", out var values) ? values : [])));
            return Task.FromResult(new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body) });
        }
    }

    private static (System.Net.HttpStatusCode, string) Page(string subject, string? next = null) => (System.Net.HttpStatusCode.OK,
        $$$"""
        {"value":[{"subject":"{{{subject}}}","isAllDay":false,"isCancelled":false,"responseStatus":{"response":"accepted"},
          "start":{"dateTime":"2026-12-17T02:00:00.0000000","timeZone":"UTC"},"end":{"dateTime":"2026-12-17T03:00:00.0000000","timeZone":"UTC"}}]
          {{{(next is null ? "" : $",\"@odata.nextLink\":\"{next}\"")}}}
        }
        """);

    private static Task<IReadOnlyList<CalendarEvent>> Read(Server server) => OutlookCalendarSource.ReadViewAsync(new HttpClient(server),
        "token-1", DateTimeOffset.Parse("2026-12-17T08:00:00+08:00"), DateTimeOffset.Parse("2026-12-24T08:00:00+08:00"), TimeZoneInfo.Utc, default);

    [Fact]
    public async Task Every_page_is_read_in_utc_with_the_token()
    {
        var server = new Server(Page("one", "https://graph.microsoft.com/v1.0/me/calendarView?$skip=1"), Page("two"));

        var events = await Read(server);

        Assert.Equal(["one", "two"], events.Select(e => e.Title));
        Assert.All(server.Requests, r => Assert.Equal(("Bearer token-1", "outlook.timezone=\"UTC\""), (r.Authorization, r.Prefer)));
        var first = server.Requests[0].Url;
        Assert.Equal("https://graph.microsoft.com/v1.0/me/calendarView", first.GetLeftPart(UriPartial.Path));
        var query = Uri.UnescapeDataString(first.Query);
        Assert.Contains("startDateTime=2026-12-17T00:00:00.0000000+00:00", query);
        Assert.Contains("endDateTime=2026-12-24T00:00:00.0000000+00:00", query);
        Assert.Contains("$select=subject,start,end,isAllDay,isCancelled,responseStatus", query);
    }

    [Theory]
    [InlineData("https://example.com/next")]
    [InlineData("http://graph.microsoft.com/next")]
    public async Task The_token_is_never_sent_anywhere_else(string next)
    {
        var server = new Server(Page("one", next), Page("two"));

        await Assert.ThrowsAsync<HttpRequestException>(() => Read(server));

        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task A_refused_call_is_an_error_not_an_empty_calendar() =>
        await Assert.ThrowsAsync<HttpRequestException>(() => Read(new Server((System.Net.HttpStatusCode.Unauthorized, "{}"))));
}
