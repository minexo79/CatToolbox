using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Calendar;
using CatToolBox.Infrastructure.Calendar;
using CatToolBox.Infrastructure.Settings;

namespace CatToolBox.Infrastructure.Tests.Calendar;

public sealed class CalDavTests : IDisposable
{
    private static readonly TimeZoneInfo Taipei = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(8), "t", "t");
    private static readonly DateTimeOffset From = DateTimeOffset.Parse("2026-12-22T00:00:00+08:00");
    private static readonly DateTimeOffset To = From.AddDays(7);
    private static long Ms(string iso) => DateTimeOffset.Parse(iso).ToUnixTimeMilliseconds();

    private sealed class TaipeiClock : TimeProvider { public override TimeZoneInfo LocalTimeZone => Taipei; }

    /// <summary>A pretend CalDAV server: one handler per host, answering by method and path.</summary>
    private sealed class FakeServer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Multi(string xml) =>
        new((HttpStatusCode)207) { Content = new StringContent($"""<?xml version="1.0"?><d:multistatus xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">{xml}</d:multistatus>""", Encoding.UTF8, "application/xml") };

    private static string Ics(string body) => $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//t//EN\r\n{body}\r\nEND:VCALENDAR\r\n";

    private static string Entry(string ics) => $"<d:response><d:href>/x.ics</d:href><d:propstat><d:prop><c:calendar-data><![CDATA[{ics}]]></c:calendar-data></d:prop></d:propstat></d:response>";

    private const string Discovery = """
        <d:response><d:href>/dav/</d:href><d:propstat><d:prop>
          <d:resourcetype><d:collection/></d:resourcetype>
          <d:current-user-principal><d:href>/dav/principals/me/</d:href></d:current-user-principal>
        </d:prop></d:propstat></d:response>
        """;

    private static HttpResponseMessage Server(HttpRequestMessage r, string calendarEvents)
    {
        var path = r.RequestUri!.AbsolutePath;
        if (r.Method.Method == "PROPFIND" && path == "/dav/")
            return Multi(Discovery);
        if (r.Method.Method == "PROPFIND" && path == "/dav/principals/me/")
            return Multi("<d:response><d:href>/dav/principals/me/</d:href><d:propstat><d:prop><c:calendar-home-set><d:href>/dav/calendars/me/</d:href></c:calendar-home-set></d:prop></d:propstat></d:response>");
        if (r.Method.Method == "PROPFIND" && path == "/dav/calendars/me/")
            return Multi("""
                <d:response><d:href>/dav/calendars/me/</d:href><d:propstat><d:prop><d:resourcetype><d:collection/></d:resourcetype></d:prop></d:propstat></d:response>
                <d:response><d:href>/dav/calendars/me/personal/</d:href><d:propstat><d:prop>
                  <d:resourcetype><d:collection/><c:calendar/></d:resourcetype><d:displayname>Personal</d:displayname>
                  <c:supported-calendar-component-set><c:comp name="VEVENT"/></c:supported-calendar-component-set></d:prop></d:propstat></d:response>
                <d:response><d:href>/dav/calendars/me/tasks/</d:href><d:propstat><d:prop>
                  <d:resourcetype><d:collection/><c:calendar/></d:resourcetype><d:displayname>Tasks</d:displayname>
                  <c:supported-calendar-component-set><c:comp name="VTODO"/></c:supported-calendar-component-set></d:prop></d:propstat></d:response>
                """);
        if (r.Method.Method == "REPORT" && path == "/dav/calendars/me/personal/")
            return Multi(calendarEvents);
        return new(HttpStatusCode.NotFound);
    }

    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "cattoolbox-caldav-" + Guid.NewGuid().ToString("N")));

    public CalDavTests() => _paths.EnsureCreated();
    public void Dispose() => Directory.Delete(_paths.Root, recursive: true);

    private (CalDavCalendarSource Source, JsonSettingsService Settings, DpapiSecretStore Secrets) Make(FakeServer server)
    {
        var settings = new JsonSettingsService(_paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
        var secrets = new DpapiSecretStore(_paths, NullLogger<DpapiSecretStore>.Instance);
        return (new CalDavCalendarSource(settings, secrets, new TaipeiClock(), () => server), settings, secrets);
    }

    [Fact]
    public async Task Adding_an_account_discovers_its_event_calendars_and_stores_the_password_only_encrypted()
    {
        var (source, settings, secrets) = Make(new(r => Server(r, "")));
        var account = await source.AddAccountAsync("Home", "https://nas.example.com/dav/", "me", "p@ss", default);

        Assert.Equal(["https://nas.example.com/dav/calendars/me/personal/"], account.Calendars);   // the VTODO list is not a calendar of events
        Assert.Equal(CalendarLink.Linked, source.Link);
        Assert.Equal("p@ss", secrets.Get(account.PasswordSecretName));
        Assert.DoesNotContain("p@ss", File.ReadAllText(Path.Combine(_paths.Root, "settings.json")));
        Assert.Single(settings.Current.Calendar.CalDavAccounts);
    }

    [Fact]
    public async Task There_is_no_limit_on_how_many_accounts_are_added()
    {
        var (source, settings, _) = Make(new(r => Server(r, "")));
        for (var i = 0; i < 6; i++)
            await source.AddAccountAsync($"A{i}", "https://nas.example.com/dav/", $"user{i}", "pw", default);
        Assert.Equal(6, settings.Current.Calendar.CalDavAccounts.Count);
        Assert.Equal(6, settings.Current.Calendar.CalDavAccounts.Select(a => a.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("http://nas.example.com/dav/")]
    [InlineData("not a url")]
    [InlineData("https://user:pw@nas.example.com/dav/")]
    public async Task Only_a_plain_https_address_is_accepted(string url)
    {
        var server = new FakeServer(r => Server(r, ""));
        var (source, settings, _) = Make(server);
        var ex = await Assert.ThrowsAsync<CalendarConnectException>(() => source.AddAccountAsync("x", url, "me", "pw", default));
        Assert.Equal("Calendar.Error.CalDavUrl", ex.Key);
        Assert.Empty(server.Requests);
        Assert.Empty(settings.Current.Calendar.CalDavAccounts);
    }

    [Fact]
    public async Task A_wrong_password_saves_nothing()
    {
        var (source, settings, _) = Make(new(_ => new(HttpStatusCode.Unauthorized)));
        var ex = await Assert.ThrowsAsync<CalendarConnectException>(() => source.AddAccountAsync("x", "https://nas.example.com/dav/", "me", "bad", default));
        Assert.Equal("Calendar.Error.CalDavLogin", ex.Key);
        Assert.Empty(settings.Current.Calendar.CalDavAccounts);
        Assert.Equal(CalendarLink.NotLinked, source.Link);
    }

    [Fact]
    public async Task An_unreachable_server_is_a_server_error_not_a_crash()
    {
        var (source, _, _) = Make(new(_ => new(HttpStatusCode.InternalServerError)));
        var ex = await Assert.ThrowsAsync<CalendarConnectException>(() => source.AddAccountAsync("x", "https://nas.example.com/dav/", "me", "pw", default));
        Assert.Equal("Calendar.Error.CalDavServer", ex.Key);
    }

    [Fact]
    public async Task Fetching_maps_timed_all_day_recurring_and_leaves_out_cancelled_and_declined()
    {
        var events = string.Concat(
            Entry(Ics("BEGIN:VEVENT\r\nUID:1\r\nSUMMARY:週會\r\nDTSTART:20261223T020000Z\r\nDTEND:20261223T030000Z\r\nEND:VEVENT")),
            Entry(Ics("BEGIN:VEVENT\r\nUID:2\r\nSUMMARY:放假\r\nDTSTART;VALUE=DATE:20261225\r\nDTEND;VALUE=DATE:20261226\r\nEND:VEVENT")),
            Entry(Ics("BEGIN:VEVENT\r\nUID:3\r\nSUMMARY:每日\r\nDTSTART:20261221T010000Z\r\nDTEND:20261221T013000Z\r\nRRULE:FREQ=DAILY;COUNT=5\r\nEND:VEVENT")),
            Entry(Ics("BEGIN:VEVENT\r\nUID:4\r\nSUMMARY:取消\r\nSTATUS:CANCELLED\r\nDTSTART:20261223T050000Z\r\nDTEND:20261223T060000Z\r\nEND:VEVENT")),
            Entry(Ics("BEGIN:VEVENT\r\nUID:5\r\nSUMMARY:婉拒\r\nDTSTART:20261223T070000Z\r\nDTEND:20261223T080000Z\r\nATTENDEE;PARTSTAT=DECLINED:mailto:me@example.com\r\nEND:VEVENT")),
            Entry("garbage that is not a calendar"));
        var (source, _, _) = Make(new(r => Server(r, events)));
        await source.AddAccountAsync("Home", "https://nas.example.com/dav/", "me@example.com", "pw", default);

        var result = await source.FetchAsync(From, To, default);

        Assert.Contains(new CalendarEvent("週會", Ms("2026-12-23T02:00:00Z"), Ms("2026-12-23T03:00:00Z"), "caldav", false), result);
        Assert.Contains(new CalendarEvent("放假", Ms("2026-12-25T00:00:00+08:00"), Ms("2026-12-26T00:00:00+08:00"), "caldav", true), result);
        Assert.Equal(["2026-12-22T01:00:00Z", "2026-12-23T01:00:00Z", "2026-12-24T01:00:00Z", "2026-12-25T01:00:00Z"],
            result.Where(e => e.Title == "每日").Select(e => DateTimeOffset.FromUnixTimeMilliseconds(e.StartMs).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")).Order());
        Assert.DoesNotContain(result, e => e.Title is "取消" or "婉拒");
        Assert.All(result, e => Assert.Equal("caldav", e.Source));
    }

    [Fact]
    public async Task Every_request_carries_basic_authentication_and_stays_on_the_server_host()
    {
        var server = new FakeServer(r => Server(r, ""));
        var (source, _, _) = Make(server);
        await source.AddAccountAsync("Home", "https://nas.example.com/dav/", "me", "pw", default);
        await source.FetchAsync(From, To, default);
        Assert.All(server.Requests, r =>
        {
            Assert.Equal("Basic", r.Headers.Authorization?.Scheme);
            Assert.Equal("nas.example.com", r.RequestUri!.Host);
        });
    }

    [Fact]
    public async Task A_redirect_to_another_host_is_refused_so_the_password_never_leaves()
    {
        var server = new FakeServer(r => r.RequestUri!.Host == "nas.example.com"
            ? new(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example.org/dav/") } }
            : new(HttpStatusCode.OK));
        var (source, _, _) = Make(server);
        await Assert.ThrowsAsync<CalendarConnectException>(() => source.AddAccountAsync("x", "https://nas.example.com/dav/", "me", "pw", default));
        Assert.DoesNotContain(server.Requests, r => r.RequestUri!.Host == "evil.example.org");
    }

    [Fact]
    public async Task One_account_with_a_wrong_password_needs_a_login_while_the_others_keep_working()
    {
        var good = Entry(Ics("BEGIN:VEVENT\r\nUID:1\r\nSUMMARY:週會\r\nDTSTART:20261223T020000Z\r\nDTEND:20261223T030000Z\r\nEND:VEVENT"));
        var revoked = false;
        var (source, settings, secrets) = Make(new(r =>
            r.Headers.Authorization!.Parameter == Convert.ToBase64String(Encoding.UTF8.GetBytes("b:pw")) && revoked
                ? new(HttpStatusCode.Unauthorized) : Server(r, good)));
        var a = await source.AddAccountAsync("A", "https://nas.example.com/dav/", "a", "pw", default);
        var b = await source.AddAccountAsync("B", "https://nas.example.com/dav/", "b", "pw", default);

        revoked = true;
        var result = await source.FetchAsync(From, To, default);

        Assert.Single(result);   // account A is read; account B has nothing remembered yet
        Assert.Equal(CalendarLink.Linked, source.LinkOf(a.Id));
        Assert.Equal(CalendarLink.NeedsLogin, source.LinkOf(b.Id));
        Assert.Equal(CalendarLink.NeedsLogin, source.Link);
        Assert.Equal(2, settings.Current.Calendar.CalDavAccounts.Count);
        _ = secrets;
    }

    [Fact]
    public async Task When_every_account_fails_the_fetch_fails_so_the_old_events_are_kept()
    {
        var failing = false;
        var (source, _, _) = Make(new(r => failing ? new(HttpStatusCode.ServiceUnavailable) : Server(r, "")));
        await source.AddAccountAsync("A", "https://nas.example.com/dav/", "a", "pw", default);
        failing = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => source.FetchAsync(From, To, default));
    }

    [Fact]
    public async Task A_failed_account_keeps_the_events_it_last_returned()
    {
        var good = Entry(Ics("BEGIN:VEVENT\r\nUID:1\r\nSUMMARY:週會\r\nDTSTART:20261223T020000Z\r\nDTEND:20261223T030000Z\r\nEND:VEVENT"));
        var down = false;
        var (source, _, _) = Make(new(r => down && r.Headers.Authorization!.Parameter == Convert.ToBase64String(Encoding.UTF8.GetBytes("b:pw"))
            ? new(HttpStatusCode.ServiceUnavailable) : Server(r, good)));
        await source.AddAccountAsync("A", "https://nas.example.com/dav/", "a", "pw", default);
        await source.AddAccountAsync("B", "https://nas.example.com/dav/", "b", "pw", default);
        Assert.Equal(2, (await source.FetchAsync(From, To, default)).Count);
        down = true;
        Assert.Equal(2, (await source.FetchAsync(From, To, default)).Count);
    }

    [Fact]
    public async Task Removing_one_account_forgets_its_password_and_leaves_the_others()
    {
        var (source, settings, secrets) = Make(new(r => Server(r, "")));
        var a = await source.AddAccountAsync("A", "https://nas.example.com/dav/", "a", "pw", default);
        var b = await source.AddAccountAsync("B", "https://nas.example.com/dav/", "b", "pw", default);

        source.RemoveAccount(a.Id);

        Assert.Equal([b.Id], settings.Current.Calendar.CalDavAccounts.Select(x => x.Id));
        Assert.Equal("", secrets.Get(a.PasswordSecretName));
        Assert.Equal("pw", secrets.Get(b.PasswordSecretName));
        await source.DisconnectAsync();
        Assert.Equal(CalendarLink.NotLinked, source.Link);
        Assert.Equal("", secrets.Get(b.PasswordSecretName));
    }

    [Fact]
    public void Settings_drop_accounts_with_an_unsafe_address_or_a_repeated_id()
    {
        var settings = new CalendarSettings
        {
            CalDavAccounts =
            [
                new() { Id = "1", ServerUrl = "https://a.example.com/" },
                new() { Id = "1", ServerUrl = "https://b.example.com/" },
                new() { Id = "2", ServerUrl = "http://plain.example.com/" },
            ],
        }.Normalize();
        Assert.Equal(["https://a.example.com/"], settings.CalDavAccounts.Select(a => a.ServerUrl));
    }
}
