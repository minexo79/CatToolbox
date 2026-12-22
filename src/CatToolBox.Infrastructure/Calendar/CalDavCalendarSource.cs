using System.Collections.Concurrent;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>
/// Any number of CalDAV accounts (Nextcloud, ownCloud, Synology, QNAP, …), read only, all reported under the kind "caldav".
///   AddAccountAsync → looks the server up with the typed login; only a working login is saved (settings.json holds the
///                     address, the user name and the calendar URLs; the password goes to secrets\ encrypted)
///   FetchAsync      → every account's calendars, one REPORT each. An account that fails keeps its last events; a wrong password
///                     marks only that account as needing a new login; nothing is returned only when every account failed.
/// Server addresses must be https; the password is sent to that host only.
/// </summary>
public sealed class CalDavCalendarSource : ICalendarSource
{
    private readonly ISettingsService _settings;
    private readonly ISecretStore _secrets;
    private readonly Func<HttpMessageHandler> _handler;
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, bool> _needsLogin = new();
    private readonly ConcurrentDictionary<string, IReadOnlyList<CalendarEvent>> _lastGood = new();

    public CalDavCalendarSource(ISettingsService settings, ISecretStore secrets, TimeProvider clock)
        : this(settings, secrets, clock, () => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { }

    internal CalDavCalendarSource(ISettingsService settings, ISecretStore secrets, TimeProvider clock, Func<HttpMessageHandler> handler)
    {
        _settings = settings;
        _secrets = secrets;
        _clock = clock;
        _handler = handler;
    }

    public string Id => CalendarSourceIds.CalDav;

    public IReadOnlyList<CalDavAccount> Accounts => _settings.Current.Calendar.CalDavAccounts;
    public string Account => string.Join(", ", Accounts.Select(a => a.Name.Length > 0 ? a.Name : a.Username));
    public CalendarLink Link => Accounts.Count == 0 ? CalendarLink.NotLinked
        : Accounts.Any(a => LinkOf(a.Id) == CalendarLink.NeedsLogin) ? CalendarLink.NeedsLogin : CalendarLink.Linked;

    public CalendarLink LinkOf(string accountId) =>
        Accounts.All(a => a.Id != accountId) ? CalendarLink.NotLinked : _needsLogin.GetValueOrDefault(accountId) ? CalendarLink.NeedsLogin : CalendarLink.Linked;

    public Task ConnectAsync(CancellationToken ct) => throw new NotSupportedException("Add CalDAV accounts with AddAccountAsync.");

    /// <summary>
    /// Checks the login against the server and saves the account with every calendar it finds. Returns the saved account.
    /// Throws <see cref="CalendarConnectException"/> with a message key when the address, the login or the server is not usable.
    /// </summary>
    public async Task<CalDavAccount> AddAccountAsync(string name, string serverUrl, string username, string password, CancellationToken ct)
    {
        if (!CalDavAccount.IsValidUrl(serverUrl))
            throw new CalendarConnectException("Calendar.Error.CalDavUrl", "address is not https");
        if (string.IsNullOrWhiteSpace(username) || password.Length == 0)
            throw new CalendarConnectException("Calendar.Error.CalDavLogin", "missing login");

        var account = new CalDavAccount { Name = name, ServerUrl = serverUrl, Username = username }.Normalize();
        IReadOnlyList<CalDavCalendarInfo> calendars;
        try
        {
            using var http = new HttpClient(_handler(), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(30) };
            calendars = await new CalDavClient(http, account.Username, password).DiscoverAsync(new Uri(account.ServerUrl), ct);
        }
        catch (CalendarLoginRequiredException)
        {
            throw new CalendarConnectException("Calendar.Error.CalDavLogin", "401/403");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Xml.XmlException && !ct.IsCancellationRequested)
        {
            throw new CalendarConnectException("Calendar.Error.CalDavServer", ex.GetType().Name + (ex is HttpRequestException { StatusCode: { } s } ? $" {(int)s}" : ""));
        }
        if (calendars.Count == 0)
            throw new CalendarConnectException("Calendar.Error.CalDavNoCalendar", "no calendar found");

        account = account with
        {
            Name = account.Name.Length > 0 ? account.Name : new Uri(account.ServerUrl).Host,
            Calendars = [.. calendars.Select(c => c.Url)],
        };
        _secrets.Set(account.PasswordSecretName, password);
        _settings.Update(_settings.Current with
        {
            Calendar = _settings.Current.Calendar with { CalDavAccounts = [.. Accounts, account] },
        });
        return account;
    }

    /// <summary>Forgets one account: its password, its entry in the settings and its remembered events.</summary>
    public void RemoveAccount(string accountId)
    {
        _secrets.Set(CalDavAccount.PasswordSecretNameFor(accountId), "");
        _needsLogin.TryRemove(accountId, out _);
        _lastGood.TryRemove(accountId, out _);
        _settings.Update(_settings.Current with
        {
            Calendar = _settings.Current.Calendar with { CalDavAccounts = [.. Accounts.Where(a => a.Id != accountId)] },
        });
    }

    /// <summary>Forgets every CalDAV account.</summary>
    public Task DisconnectAsync()
    {
        foreach (var account in Accounts.ToList())
            RemoveAccount(account.Id);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<CalendarEvent>> FetchAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var accounts = Accounts.ToList();
        var results = await Task.WhenAll(accounts.Select(a => FetchAccountAsync(a, from, to, ct)));

        var events = new List<CalendarEvent>();
        var failures = 0;
        var unknown = false;   // an account failed for a reason other than its login and has nothing remembered (e.g. just after a restart)
        for (var i = 0; i < accounts.Count; i++)
        {
            if (results[i] is { } fresh)
                events.AddRange(_lastGood[accounts[i].Id] = fresh);
            else
            {
                failures++;
                if (_lastGood.TryGetValue(accounts[i].Id, out var old))
                    events.AddRange(old);
                else if (!_needsLogin.GetValueOrDefault(accounts[i].Id))
                    unknown = true;
            }
        }
        if (accounts.Count > 0 && failures == accounts.Count)
        {
            if (accounts.Any(a => _needsLogin.GetValueOrDefault(a.Id)))
                throw new CalendarLoginRequiredException();
            throw new HttpRequestException("Every CalDAV account failed");
        }
        if (unknown)
            throw new HttpRequestException("A CalDAV account could not be read yet");   // the sync keeps the source's previous events instead of dropping that account's
        return events;
    }

    /// <summary>One account's events, or null when it could not be read.</summary>
    private async Task<IReadOnlyList<CalendarEvent>?> FetchAccountAsync(CalDavAccount account, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var password = _secrets.Get(account.PasswordSecretName);
        if (password.Length == 0)
        {
            _needsLogin[account.Id] = true;
            return null;
        }
        try
        {
            using var http = new HttpClient(_handler(), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(30) };
            var client = new CalDavClient(http, account.Username, password);
            var zone = _clock.LocalTimeZone;
            var events = new List<CalendarEvent>();
            foreach (var calendar in account.Calendars)
                foreach (var ics in await client.QueryAsync(new Uri(calendar), from, to, ct))
                    events.AddRange(CalDavEvents.Parse(ics, from, to, zone, account.Username));
            _needsLogin[account.Id] = false;
            return events;
        }
        catch (CalendarLoginRequiredException)
        {
            _needsLogin[account.Id] = true;
            return null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is not OperationCanceledException or TaskCanceledException)
        {
            return null;   // any other failure of this account must not take the others down
        }
    }
}
