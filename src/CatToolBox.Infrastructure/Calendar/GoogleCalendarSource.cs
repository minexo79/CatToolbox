using System.Globalization;
using System.Net;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>
/// Google Calendar, read only.
///   ConnectAsync → system browser (PKCE, localhost callback) → token in secrets\ → remember the primary calendar's id as the account
///   FetchAsync   → stored token only, never a browser; no token, a revoked grant or a 401 → NeedsLogin
///                → every calendar the user has ticked, recurring events expanded by Google
/// </summary>
public sealed class GoogleCalendarSource(ISettingsService settings, ISecretStore secrets) : ICalendarSource
{
    public const string ClientSecretName = "google-client-secret";
    private const string AccountName = "google-account";
    private const string User = "user";
    private static readonly string[] Scopes =
    [
        "https://www.googleapis.com/auth/calendar.events.readonly",
        "https://www.googleapis.com/auth/calendar.calendarlist.readonly",
    ];

    private readonly GoogleTokenStore _tokens = new(secrets);
    private volatile bool _needsLogin;

    public string Id => CalendarSourceIds.Google;
    public string Account => secrets.Get(AccountName);
    public CalendarLink Link => Account.Length == 0 ? CalendarLink.NotLinked : _needsLogin ? CalendarLink.NeedsLogin : CalendarLink.Linked;

    public async Task ConnectAsync(CancellationToken ct)
    {
        var client = ClientSecrets() ?? throw new InvalidOperationException("Calendar.Error.MissingClient");
        // Authorised into memory first: a cancelled or failed sign-in leaves the existing link as it was.
        var memory = new MemorySecrets();
        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(client, Scopes, User, ct, new GoogleTokenStore(memory));
        using var service = Service(credential);
        List<CalendarListEntry> list;
        try
        {
            list = await ListCalendarsAsync(service, ct);
        }
        catch (GoogleApiException ex)
        {
            throw ConnectError(ex);
        }
        var account = list.FirstOrDefault(c => c.Primary == true)?.Id ?? "Google";
        await _tokens.StoreAsync(User, credential.Token);
        secrets.Set(AccountName, account);
        _needsLogin = false;
    }

    /// <summary>Why Google refused the first API call after a sign-in. Only the status and Google's reason code are kept.</summary>
    internal static CalendarConnectException ConnectError(GoogleApiException ex)
    {
        var reason = ex.Error?.Errors?.FirstOrDefault()?.Reason;
        var key = reason switch
        {
            "accessNotConfigured" => "Calendar.Error.ApiDisabled",
            "insufficientPermissions" => "Calendar.Error.Scopes",
            _ => "Calendar.Error.Connect",
        };
        return new(key, $"{(int)ex.HttpStatusCode} {reason}".TrimEnd());
    }

    public Task DisconnectAsync()
    {
        secrets.Set(AccountName, "");
        _needsLogin = false;
        return _tokens.ClearAsync();
    }

    public async Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        if (ClientSecrets() is not { } client)
            throw LoginRequired();
        using var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = client, Scopes = Scopes, DataStore = _tokens,
        });
        var token = await flow.LoadTokenAsync(User, ct);
        if (token is null)
            throw LoginRequired();
        using var service = Service(new UserCredential(flow, User, token));
        try
        {
            var events = new List<CalendarEvent>();
            foreach (var calendar in (await ListCalendarsAsync(service, ct)).Where(c => c.Selected == true))
            {
                var request = service.Events.List(calendar.Id);
                request.TimeMinDateTimeOffset = from;
                request.TimeMaxDateTimeOffset = to;
                request.SingleEvents = true;
                request.OrderBy = EventsResource.ListRequest.OrderByEnum.StartTime;
                do
                {
                    var page = await request.ExecuteAsync(ct);
                    events.AddRange((page.Items ?? []).Select(e => Map(e, TimeZoneInfo.Local)).OfType<CalendarEvent>());
                    request.PageToken = page.NextPageToken;
                } while (!string.IsNullOrEmpty(request.PageToken));
            }
            _needsLogin = false;
            return events;
        }
        catch (TokenResponseException ex) when (ex.Error?.Error == "invalid_grant")
        {
            throw LoginRequired();
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.Unauthorized)
        {
            throw LoginRequired();
        }
    }

    /// <summary>One API event as ours; null when it is cancelled or the user declined it.</summary>
    internal static CalendarEvent? Map(Event e, TimeZoneInfo zone)
    {
        if (e.Status == "cancelled" || e.Attendees?.Any(a => a.Self == true && a.ResponseStatus == "declined") == true)
            return null;
        if (e.Start?.Date is { } startDate && e.End?.Date is { } endDate)
            return CalendarRules.AllDay(e.Summary ?? "", Date(startDate), Date(endDate), CalendarSourceIds.Google, zone);
        if (e.Start?.DateTimeDateTimeOffset is not { } start || e.End?.DateTimeDateTimeOffset is not { } end)
            return null;
        return new(e.Summary ?? "", start.ToUnixTimeMilliseconds(), end.ToUnixTimeMilliseconds(), CalendarSourceIds.Google, false);
    }

    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private CalendarLoginRequiredException LoginRequired()
    {
        _needsLogin = true;
        return new CalendarLoginRequiredException();
    }

    private ClientSecrets? ClientSecrets()
    {
        var id = settings.Current.Calendar.GoogleClientId;
        var secret = secrets.Get(ClientSecretName);
        return id.Length == 0 || secret.Length == 0 ? null : new ClientSecrets { ClientId = id, ClientSecret = secret };
    }

    private static CalendarService Service(UserCredential credential) =>
        new(new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = "CatToolBox" });

    private static async Task<List<CalendarListEntry>> ListCalendarsAsync(CalendarService service, CancellationToken ct)
    {
        var all = new List<CalendarListEntry>();
        var request = service.CalendarList.List();
        do
        {
            var page = await request.ExecuteAsync(ct);
            all.AddRange(page.Items ?? []);
            request.PageToken = page.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));
        return all;
    }

    private sealed class MemorySecrets : ISecretStore
    {
        private readonly Dictionary<string, string> _values = [];
        public string Get(string name) => _values.GetValueOrDefault(name, "");
        public void Set(string name, string value) => _values[name] = value;
    }
}
