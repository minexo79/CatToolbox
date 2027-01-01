using System.IO;
using System.Net.Http;
using System.Net;
using System.Text;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;
using CatToolBox.Core.Riserbot;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Calendar;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.Riserbot;
using CatToolBox.Core.Weather;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CatToolBox.App.Tests;

public sealed class CalendarViewModelTests : IDisposable
{
    private sealed class FakeSource(string id) : ICalendarSource
    {
        public string Id => id;
        public CalendarLink Link { get; set; }
        public string Account => Link == CalendarLink.NotLinked ? "" : "me@example.com";
        public Exception? ConnectError { get; set; }
        public int Fetches;
        public Task ConnectAsync(CancellationToken ct)
        {
            if (ConnectError is not null)
                return Task.FromException(ConnectError);
            Link = CalendarLink.Linked;
            return Task.CompletedTask;
        }
        public Task DisconnectAsync() { Link = CalendarLink.NotLinked; return Task.CompletedTask; }
        public Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            Fetches++;
            if (Link == CalendarLink.NeedsLogin)
                return Task.FromException<IReadOnlyList<CalendarEvent>>(new CalendarLoginRequiredException());
            var start = from.AddHours(30).ToUnixTimeMilliseconds();
            return Task.FromResult<IReadOnlyList<CalendarEvent>>([new("e", start, start + 1000, id, false)]);
        }
    }

    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "cattoolbox-calvm-" + Guid.NewGuid().ToString("N")));
    private readonly FakeSource _google = new("google");
    private readonly FakeSource _outlook = new("outlook");
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.Zero));
    private readonly JsonSettingsService _settings;
    private readonly DpapiSecretStore _secrets;
    private readonly CalendarSyncService _sync;

    public CalendarViewModelTests()
    {
        _paths.EnsureCreated();
        _settings = new JsonSettingsService(_paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
        _secrets = new DpapiSecretStore(_paths, NullLogger<DpapiSecretStore>.Instance);
        _sync = new CalendarSyncService([_google, _outlook], new CalendarCache(_paths, _clock, NullLogger<CalendarCache>.Instance),
            () => "-", _clock, NullLogger<CalendarSyncService>.Instance);
    }

    public void Dispose() => Directory.Delete(_paths.Root, recursive: true);

    private CalendarViewModel Create() => new(_sync, _settings, _secrets, new ImmediateDispatcher(), NullLogger<CalendarViewModel>.Instance);
    private static string T(string key) => Translator.Instance.Get(key);

    [Fact]
    public void An_account_that_was_never_linked_offers_to_connect()
    {
        var sut = Create();
        Assert.Equal(T("Calendar.State.NotLinked"), sut.Google.StatusText);
        Assert.True(sut.Google.CanConnect);
        Assert.False(sut.Google.CanDisconnect);
    }

    [Fact]
    public void The_client_ids_are_saved_as_settings()
    {
        var sut = Create();
        sut.Google.ClientId = "g-id";
        sut.Outlook.ClientId = "o-id";
        Assert.Equal("g-id", _settings.Current.Calendar.GoogleClientId);
        Assert.Equal("o-id", _settings.Current.Calendar.OutlookClientId);
    }

    [Fact]
    public void The_client_secret_is_stored_encrypted_and_not_in_settings()
    {
        var sut = Create();
        sut.SaveGoogleSecret("GOCSPX-abc");
        Assert.True(sut.HasGoogleSecret);
        Assert.Equal("GOCSPX-abc", _secrets.Get(GoogleCalendarSource.ClientSecretName));
        sut.Google.ClientId = "x";
        Assert.DoesNotContain("GOCSPX", File.ReadAllText(_paths.SettingsPath));
    }

    [Fact]
    public async Task Connecting_without_a_client_id_says_so()
    {
        var sut = Create();
        await sut.Outlook.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(T("Calendar.Error.MissingClient"), sut.Outlook.Error);
        Assert.Equal(CalendarLink.NotLinked, _outlook.Link);
    }

    [Fact]
    public async Task Connecting_links_the_account_and_syncs()
    {
        var sut = Create();
        sut.Outlook.ClientId = "o-id";
        await sut.Outlook.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(Translator.Instance.Get("Calendar.State.Linked", "me@example.com"), sut.Outlook.StatusText);
        Assert.Equal(1, _outlook.Fetches);
        Assert.Contains("1", sut.LastSyncText);
    }

    [Fact]
    public async Task A_failed_sign_in_is_shown()
    {
        _outlook.ConnectError = new InvalidOperationException("boom");
        var sut = Create();
        sut.Outlook.ClientId = "o-id";
        await sut.Outlook.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(T("Calendar.Error.Connect"), sut.Outlook.Error);
    }

    [Theory]
    [InlineData("Calendar.Error.ApiDisabled")]
    [InlineData("Calendar.Error.Scopes")]
    public async Task A_sign_in_refused_for_a_known_reason_shows_that_reason(string key)
    {
        _google.ConnectError = new CalendarConnectException(key, "403 x");
        var sut = Create();
        sut.Google.ClientId = "g-id";
        await sut.Google.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(T(key), sut.Google.Error);
    }

    [Fact]
    public async Task A_background_fetch_that_needs_a_login_shows_it()
    {
        var sut = Create();
        _google.Link = CalendarLink.NeedsLogin;
        await _sync.SyncAsync();
        Assert.Equal(T("Calendar.State.NeedsLogin"), sut.Google.StatusText);
        Assert.True(sut.Google.CanConnect);
        Assert.True(sut.Google.CanDisconnect);
    }

    [Fact]
    public async Task Disconnecting_drops_the_account_and_its_events()
    {
        _google.Link = CalendarLink.Linked;
        var sut = Create();
        await _sync.SyncAsync();
        await sut.Google.DisconnectCommand.ExecuteAsync(null);
        Assert.Equal(T("Calendar.State.NotLinked"), sut.Google.StatusText);
        Assert.Empty(_sync.Snapshot()!.Events);
    }

    [Fact]
    public void The_interval_is_saved()
    {
        var sut = Create();
        sut.IntervalMinutes = 15;
        Assert.Equal(15, _settings.Current.Calendar.SyncIntervalMinutes);
    }

    [Fact]
    public async Task The_scheduler_syncs_at_once_and_then_only_when_the_interval_has_passed()
    {
        _google.Link = CalendarLink.Linked;
        var scheduler = new CalendarScheduler(_sync, _settings, _clock);
        await scheduler.TickAsync();
        Assert.Equal(1, _google.Fetches);
        _clock.Advance(TimeSpan.FromMinutes(4));
        await scheduler.TickAsync();
        Assert.Equal(1, _google.Fetches);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await scheduler.TickAsync();
        Assert.Equal(2, _google.Fetches);
    }

    [Fact]
    public async Task The_scheduler_does_nothing_without_a_linked_account()
    {
        var scheduler = new CalendarScheduler(_sync, _settings, _clock);
        await scheduler.TickAsync();
        Assert.Null(_sync.Snapshot());
    }
}

public sealed class WeatherViewModelTests
{
    private sealed class Handler : HttpMessageHandler
    {
        public HttpStatusCode Get { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode Post { get; set; } = HttpStatusCode.OK;
        public bool Offline { get; set; }
        public string Geo { get; set; } = "{}";
        public List<string> Posted { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Offline)
                throw new HttpRequestException("refused");
            if (request.RequestUri!.Host == "geocoding-api.open-meteo.com")
                return Json(HttpStatusCode.OK, Geo);
            if (request.Method == HttpMethod.Get)
                return Json(Get, """{"values":{"weather.units":"imperial","weather.interval":30,"weather.city":"Taipei","weather.lat":25.033,"weather.lon":121.565,"weather.apiKeySet":false}}""");
            Posted.Add(await request.Content!.ReadAsStringAsync(ct));
            return Json(Post, "{}");
        }
        private static HttpResponseMessage Json(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private sealed class Store : IRiserbotSettingsStore
    {
        public RiserbotSettings Current { get; set; } = new() { Enabled = true };
        public string Token => "token-12345";
        public event EventHandler? Changed { add { } remove { } }
        public void Update(RiserbotSettings settings) { }
        public bool SetToken(string token) => true;
    }

    private sealed class Settings : ISettingsService
    {
        public AppSettings Current { get; private set; } = new();
        public event EventHandler? Changed;
        public void Update(AppSettings settings)
        {
            Current = settings.Normalize();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private readonly Handler _http = new();
    private readonly Store _store = new();
    private readonly Settings _settings = new();
    private readonly WeatherViewModel _sut;

    public WeatherViewModelTests() => _sut = Create();

    private WeatherViewModel Create()
    {
        var client = new HttpClient(_http);
        return new WeatherViewModel(new PiWeatherClient(_store, client), new GeocodingClient(client), _settings);
    }

    private WeatherSettings Saved => _settings.Current.Weather;

    private static string T(string key) => Translator.Instance.Get(key);

    [Fact]
    public async Task Loading_shows_what_the_pi_has_and_sends_nothing()
    {
        await _sut.LoadAsync();
        Assert.Equal(("Taipei", "25.033", "121.565", "imperial", 30), (_sut.City, _sut.LatText, _sut.LonText, _sut.Units, _sut.Interval));
        Assert.Empty(_http.Posted);
    }

    [Fact]
    public async Task Edit_without_pi_is_saved_locally_and_marked_pending()
    {
        _http.Offline = true;
        _sut.City = "臺中市";
        await _sut.Pending;
        Assert.Equal("臺中市", Saved.City);
        Assert.Contains("weather.city", Saved.PendingKeys);
        Assert.Equal(T("Weather.State.NotSent"), _sut.StatusText);
        Assert.Equal("臺中市", Create().City);
    }

    [Fact]
    public async Task Flush_sends_only_pending_keys_and_clears_them()
    {
        _http.Offline = true;
        _sut.City = "Taichung";
        _sut.Units = "imperial";
        await _sut.Pending;
        _http.Offline = false;
        await _sut.FlushPendingAsync();
        Assert.Equal(["""{"values":{"weather.city":"Taichung","weather.units":"imperial"}}"""], _http.Posted);
        Assert.Empty(Saved.PendingKeys);
        await _sut.FlushPendingAsync();
        Assert.Single(_http.Posted);
    }

    [Fact]
    public async Task First_load_imports_from_pi_once()
    {
        await _sut.LoadAsync();
        Assert.True(Saved.Imported);
        Assert.Equal(("Taipei", 25.033, "imperial", 30), (Saved.City, Saved.Lat, Saved.Units, Saved.IntervalMinutes));
        _http.Get = HttpStatusCode.Unauthorized;
        await _sut.LoadAsync();
        Assert.Equal("Taipei", _sut.City);
        Assert.NotEqual(T("Weather.State.Unauthorized"), _sut.StatusText);
    }

    [Fact]
    public async Task Import_never_overwrites_a_place_the_user_entered()
    {
        _http.Offline = true;
        _sut.City = "Tainan";
        _sut.LatText = "23";
        _sut.LonText = "120.2";
        await _sut.Pending;
        _http.Offline = false;
        await _sut.LoadAsync();
        Assert.Equal(("Tainan", 23, 120.2), (Saved.City, Saved.Lat, Saved.Lon));
    }

    [Fact]
    public async Task Import_fills_the_coordinates_under_a_city_typed_by_hand()
    {
        _http.Offline = true;
        _sut.City = "Tainan";
        await _sut.Pending;
        _http.Offline = false;
        await _sut.LoadAsync();
        Assert.Equal(("Tainan", 25.033, 121.565, "imperial", 30), (Saved.City, Saved.Lat, Saved.Lon, Saved.Units, Saved.IntervalMinutes));
        Assert.Equal("25.033", _sut.LatText);
    }

    [Fact]
    public async Task No_riserbot_configured_shows_saved_not_warning()
    {
        _store.Current = new RiserbotSettings { Enabled = false };
        _http.Offline = true;
        await _sut.LoadAsync();
        Assert.Equal("", _sut.StatusText);
        _sut.City = "Tainan";
        await _sut.Pending;
        Assert.Equal(T("Weather.State.Saved"), _sut.StatusText);
    }

    [Fact]
    public async Task A_wrong_token_is_shown()
    {
        _http.Get = HttpStatusCode.Unauthorized;
        await _sut.LoadAsync();
        Assert.Equal(T("Weather.State.Unauthorized"), _sut.StatusText);
    }

    [Fact]
    public async Task A_refused_value_is_shown()
    {
        await _sut.LoadAsync();
        _http.Post = HttpStatusCode.BadRequest;
        _sut.Units = "metric";
        await _sut.Pending;
        Assert.Equal(T("Weather.State.BadArgs"), _sut.StatusText);
    }

    [Fact]
    public async Task Changing_units_and_interval_sends_each_at_once()
    {
        await _sut.LoadAsync();
        _sut.Units = "metric";
        await _sut.Pending;
        _sut.Interval = 60;
        await _sut.Pending;
        Assert.Equal(["""{"values":{"weather.units":"metric"}}""", """{"values":{"weather.interval":60}}"""], _http.Posted);
        Assert.Equal(T("Weather.State.Saved"), _sut.StatusText);
    }

    [Theory]
    [InlineData("24.5", true)]
    [InlineData("91", false)]
    [InlineData("north", false)]
    public async Task A_typed_latitude_is_sent_only_when_valid(string text, bool sent)
    {
        await _sut.LoadAsync();
        _sut.LatText = text;
        await _sut.Pending;
        Assert.Equal(sent ? ["""{"values":{"weather.lat":24.5}}"""] : [], _http.Posted);
    }

    [Fact]
    public async Task A_typed_city_is_sent_as_raw_utf8()
    {
        await _sut.LoadAsync();
        _sut.City = "臺中市";
        await _sut.Pending;
        Assert.Equal(["""{"values":{"weather.city":"臺中市"}}"""], _http.Posted);
    }

    [Fact]
    public async Task Searching_needs_no_key()
    {
        _http.Geo = """{"results":[{"id":1,"name":"Taichung","latitude":24.147,"longitude":120.673}]}""";
        await _sut.LoadAsync();
        _sut.Query = "Taichung";
        await _sut.SearchCommand.ExecuteAsync(null);
        Assert.Equal("Taichung", _sut.Places.Single().Name);
        Assert.Equal("", _sut.StatusText);
    }

    [Fact]
    public async Task Picking_a_search_result_sends_city_lat_and_lon_together()
    {
        _http.Geo = """{"results":[{"id":1,"name":"Taichung","latitude":24.147,"longitude":120.673,"country":"TW"}]}""";
        await _sut.LoadAsync();
        _sut.Query = "Taichung";
        await _sut.SearchCommand.ExecuteAsync(null);
        await _sut.PickCommand.ExecuteAsync(_sut.Places.Single());
        Assert.Equal(["""{"values":{"weather.city":"Taichung","weather.lat":24.147,"weather.lon":120.673}}"""], _http.Posted);
        Assert.Equal(("Taichung", "24.147", "120.673"), (_sut.City, _sut.LatText, _sut.LonText));
        Assert.Empty(_sut.Places);
    }
}

public sealed class RiserbotVersionTextTests
{
    [Theory]
    [InlineData(false, "0.1.0", "—")]
    [InlineData(true, "0.1.0", "0.1.0")]
    public void A_version_shows_only_while_connected(bool online, string version, string expected) =>
        Assert.Equal(expected, RiserbotViewModel.VersionText(online, version));

    [Fact]
    public void A_connected_pi_that_reports_none_says_so() =>
        Assert.Equal(Translator.Instance.Get("Riserbot.Version.Unknown"), RiserbotViewModel.VersionText(true, ""));
}
