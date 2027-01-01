using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>
/// The default Outlook calendar (personal or work account), read only.
///   ConnectAsync → system browser → MSAL cache in secrets\ (DPAPI) → remember the username as the account
///   FetchAsync   → AcquireTokenSilent only; no cached account or MsalUiRequiredException → NeedsLogin, never a window
///                → GET /me/calendarView (Graph expands recurring events), times requested in UTC, every page
/// </summary>
public sealed class OutlookCalendarSource(ISettingsService settings, ISecretStore secrets, IAppPaths paths) : ICalendarSource
{
    private const string AccountName = "outlook-account";
    private static readonly string[] Scopes = ["Calendars.Read"];
    private static readonly HttpClient Http = new();
    private const string View = "https://graph.microsoft.com/v1.0/me/calendarView";

    private readonly SemaphoreSlim _appLock = new(1, 1);
    private IPublicClientApplication? _app;
    private volatile bool _needsLogin;

    public string Id => CalendarSourceIds.Outlook;
    public string Account => secrets.Get(AccountName);
    public CalendarLink Link => Account.Length == 0 ? CalendarLink.NotLinked : _needsLogin ? CalendarLink.NeedsLogin : CalendarLink.Linked;

    public async Task ConnectAsync(CancellationToken ct)
    {
        var app = await AppAsync() ?? throw new InvalidOperationException("Calendar.Error.MissingClient");
        var result = await app.AcquireTokenInteractive(Scopes)
            .WithPrompt(Prompt.SelectAccount)
            .WithUseEmbeddedWebView(false)
            .ExecuteAsync(ct);
        // One account at a time: drop any other that is still in the cache.
        foreach (var other in (await app.GetAccountsAsync()).Where(a => a.HomeAccountId.Identifier != result.Account.HomeAccountId.Identifier))
            await app.RemoveAsync(other);
        secrets.Set(AccountName, string.IsNullOrEmpty(result.Account.Username) ? "Outlook" : result.Account.Username);
        _needsLogin = false;
    }

    public async Task DisconnectAsync()
    {
        if (await AppAsync() is { } app)
            foreach (var account in await app.GetAccountsAsync())
                await app.RemoveAsync(account);
        File.Delete(Path.Combine(paths.SecretsDirectory, "msal-cache.bin"));
        secrets.Set(AccountName, "");
        _needsLogin = false;
    }

    public async Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        if (await AppAsync() is not { } app || (await app.GetAccountsAsync()).FirstOrDefault() is not { } account)
            throw LoginRequired();
        AuthenticationResult token;
        try
        {
            token = await app.AcquireTokenSilent(Scopes, account).ExecuteAsync(ct);
        }
        catch (MsalUiRequiredException)
        {
            throw LoginRequired();
        }

        var events = await ReadViewAsync(Http, token.AccessToken, from, to, TimeZoneInfo.Local, ct);
        _needsLogin = false;
        return events;
    }

    internal sealed record GraphEvent(string? Subject, bool? IsAllDay, bool? IsCancelled, GraphTime? Start, GraphTime? End, GraphResponse? ResponseStatus);
    internal sealed record GraphTime(string? DateTime);
    internal sealed record GraphResponse(string? Response);
    private sealed record GraphPage(List<GraphEvent>? Value, [property: JsonPropertyName("@odata.nextLink")] string? NextLink);

    /// <summary>All events of the window. An answer other than success is an <see cref="HttpRequestException"/>.</summary>
    internal static async Task<IReadOnlyList<CalendarEvent>> ReadViewAsync(HttpClient http, string token, DateTimeOffset from,
        DateTimeOffset to, TimeZoneInfo zone, CancellationToken ct)
    {
        static string Time(DateTimeOffset value) => Uri.EscapeDataString(value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));

        var events = new List<CalendarEvent>();
        var next = $"{View}?startDateTime={Time(from)}&endDateTime={Time(to)}"
            + "&$select=subject,start,end,isAllDay,isCancelled,responseStatus&$top=100";
        while (!string.IsNullOrEmpty(next))
        {
            var url = new Uri(next);
            // The next page's address comes from the answer; the token only ever goes to Graph.
            if (url.Scheme != Uri.UriSchemeHttps || url.Host != "graph.microsoft.com")
                throw new HttpRequestException("The calendar's next page is not on Microsoft Graph.");

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            var page = JsonSerializer.Deserialize<GraphPage>(await response.Content.ReadAsStringAsync(ct), JsonSerializerOptions.Web);
            events.AddRange((page?.Value ?? []).Select(e => Map(e, zone)).OfType<CalendarEvent>());
            next = page?.NextLink;
        }

        return events;
    }

    /// <summary>One Graph event as ours; null when it is cancelled or the user declined it.</summary>
    internal static CalendarEvent? Map(GraphEvent e, TimeZoneInfo zone)
    {
        if (e.IsCancelled == true || string.Equals(e.ResponseStatus?.Response, "declined", StringComparison.OrdinalIgnoreCase))
            return null;
        if (Utc(e.Start?.DateTime) is not { } start || Utc(e.End?.DateTime) is not { } end)
            return null;
        if (e.IsAllDay == true)
            return CalendarRules.AllDay(e.Subject ?? "", NearestDate(start), NearestDate(end), CalendarSourceIds.Outlook, zone);
        return new(e.Subject ?? "", start.ToUnixTimeMilliseconds(), end.ToUnixTimeMilliseconds(), CalendarSourceIds.Outlook, false);
    }

    // An all-day boundary is a midnight, which Graph may return as is or converted to UTC: the nearest midnight is the date meant.
    private static DateOnly NearestDate(DateTimeOffset value) => DateOnly.FromDateTime(value.UtcDateTime.AddHours(12));

    private static DateTimeOffset? Utc(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value) ? value : null;

    private CalendarLoginRequiredException LoginRequired()
    {
        _needsLogin = true;
        return new CalendarLoginRequiredException();
    }

    /// <summary>The MSAL client for the current Application ID (rebuilt when the ID changes); null when no ID is set.</summary>
    private async Task<IPublicClientApplication?> AppAsync()
    {
        var id = settings.Current.Calendar.OutlookClientId;
        if (id.Length == 0)
            return null;
        await _appLock.WaitAsync();
        try
        {
            if (_app?.AppConfig.ClientId == id)
                return _app;
            var app = PublicClientApplicationBuilder.Create(id)
                .WithAuthority(AadAuthorityAudience.AzureAdAndPersonalMicrosoftAccount)
                .WithRedirectUri("http://localhost")
                .Build();
            var storage = new StorageCreationPropertiesBuilder("msal-cache.bin", paths.SecretsDirectory).Build();
            (await MsalCacheHelper.CreateAsync(storage)).RegisterCache(app.UserTokenCache);
            return _app = app;
        }
        finally
        {
            _appLock.Release();
        }
    }
}
