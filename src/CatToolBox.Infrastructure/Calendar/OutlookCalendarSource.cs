using System.Globalization;
using Microsoft.Graph;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;
using CatToolBox.Infrastructure.Secrets;
using GraphEvent = Microsoft.Graph.Models.Event;
using ResponseType = Microsoft.Graph.Models.ResponseType;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>
/// The default Outlook calendar (personal or work account), read only.
///   ConnectAsync → system browser → MSAL cache (Windows: DPAPI file in secrets\; macOS: login Keychain) → remember the username as the account
///   FetchAsync   → AcquireTokenSilent only; no cached account or MsalUiRequiredException → NeedsLogin, never a window
///                → calendarView (Graph expands recurring events), times requested in UTC
/// </summary>
public sealed class OutlookCalendarSource(ISettingsService settings, ISecretStore secrets, IAppPaths paths) : ICalendarSource
{
    private const string AccountName = "outlook-account";
    private const string CacheFile = "msal-cache.bin";
    private static readonly string[] Scopes = ["Calendars.Read"];

    private readonly SemaphoreSlim _appLock = new(1, 1);
    private IPublicClientApplication? _app;
    private volatile bool _needsLogin;

    /// <summary>Keeps the MSAL cache as a plain file in secrets\ instead of DPAPI / the Keychain. Tests only: they must not touch the user's Keychain.</summary>
    internal bool UnprotectedTokenCache { get; init; }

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
        File.Delete(Path.Combine(paths.SecretsDirectory, CacheFile));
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

        using var graph = new GraphServiceClient(new BaseBearerTokenAuthenticationProvider(new FixedToken(token.AccessToken)));
        var view = graph.Me.CalendarView;
        var events = new List<GraphEvent>();
        var page = await view.GetAsync(request =>
        {
            request.QueryParameters.StartDateTime = from.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
            request.QueryParameters.EndDateTime = to.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
            request.QueryParameters.Select = ["subject", "start", "end", "isAllDay", "isCancelled", "responseStatus"];
            request.QueryParameters.Top = 100;
            request.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
        }, ct);
        while (page is not null)
        {
            events.AddRange(page.Value ?? []);
            if (string.IsNullOrEmpty(page.OdataNextLink))
                break;
            page = await view.WithUrl(page.OdataNextLink).GetAsync(request => request.Headers.Add("Prefer", "outlook.timezone=\"UTC\""), ct);
        }
        _needsLogin = false;
        return [.. events.Select(e => Map(e, TimeZoneInfo.Local)).OfType<CalendarEvent>()];
    }

    /// <summary>One Graph event as ours; null when it is cancelled or the user declined it.</summary>
    internal static CalendarEvent? Map(GraphEvent e, TimeZoneInfo zone)
    {
        if (e.IsCancelled == true || e.ResponseStatus?.Response == ResponseType.Declined)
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
            var builder = new StorageCreationPropertiesBuilder(CacheFile, paths.SecretsDirectory);
            var storage = UnprotectedTokenCache
                ? builder.WithUnprotectedFile()
                : builder.WithMacKeyChain(SecretProtectors.KeychainService, "msal-cache");   // ignored on Windows (DPAPI file)
            (await MsalCacheHelper.CreateAsync(storage.Build())).RegisterCache(app.UserTokenCache);
            return _app = app;
        }
        finally
        {
            _appLock.Release();
        }
    }

    private sealed class FixedToken(string token) : IAccessTokenProvider
    {
        public AllowedHostsValidator AllowedHostsValidator { get; } = new(["graph.microsoft.com"]);
        public Task<string> GetAuthorizationTokenAsync(Uri uri, Dictionary<string, object>? additionalAuthenticationContext = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(AllowedHostsValidator.IsUrlHostValid(uri) ? token : "");
    }
}
