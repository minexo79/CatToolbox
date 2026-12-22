using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;
using CatToolBox.Infrastructure.Calendar;
using Microsoft.Extensions.Logging;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>The calendar tab of the RiserBot page: the Google and Outlook accounts, any number of CalDAV accounts, the sync interval and the last result.</summary>
public sealed partial class CalendarViewModel : ObservableObject
{
    private readonly CalendarSyncService _sync;
    private readonly ISettingsService _settings;
    private readonly ISecretStore _secrets;

    public CalendarViewModel(CalendarSyncService sync, ISettingsService settings, ISecretStore secrets, IUiDispatcher ui, ILogger<CalendarViewModel> log)
    {
        _sync = sync;
        _settings = settings;
        _secrets = secrets;
        Google = new(Source(CalendarSourceIds.Google), sync, log, settings.Current.Calendar.GoogleClientId,
            id => Save(c => c with { GoogleClientId = id }));
        Outlook = new(Source(CalendarSourceIds.Outlook), sync, log, settings.Current.Calendar.OutlookClientId,
            id => Save(c => c with { OutlookClientId = id }));
        CalDav = new(_sync.Sources.OfType<CalDavCalendarSource>().FirstOrDefault(), sync, log);
        _intervalMinutes = settings.Current.Calendar.SyncIntervalMinutes;
        _hasGoogleSecret = secrets.Get(GoogleCalendarSource.ClientSecretName).Length > 0;
        sync.Attempted += (_, _) => ui.Post(Refresh);
        sync.Changed += (_, _) => ui.Post(Refresh);
        Translator.Instance.LanguageChanged += (_, _) => Refresh();
        Refresh();
    }

    public CalendarAccountViewModel Google { get; }
    public CalendarAccountViewModel Outlook { get; }
    public CalDavSectionViewModel CalDav { get; }
    public IReadOnlyList<int> Intervals => CalendarSettings.Intervals;

    [ObservableProperty] private int _intervalMinutes;
    [ObservableProperty] private bool _hasGoogleSecret;
    [ObservableProperty] private string _lastSyncText = "";

    partial void OnIntervalMinutesChanged(int value) => Save(c => c with { SyncIntervalMinutes = value });

    /// <summary>Stores a typed client secret; blank keeps the stored one.</summary>
    public void SaveGoogleSecret(string secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
            return;
        _secrets.Set(GoogleCalendarSource.ClientSecretName, secret.Trim());
        HasGoogleSecret = true;
    }

    [RelayCommand]
    private Task SyncNow() => _sync.SyncAsync();

    private ICalendarSource Source(string id) => _sync.Sources.First(s => s.Id == id);

    private void Save(Func<CalendarSettings, CalendarSettings> change) =>
        _settings.Update(_settings.Current with { Calendar = change(_settings.Current.Calendar) });

    private void Refresh()
    {
        Google.Refresh();
        Outlook.Refresh();
        CalDav.Refresh();
        var t = Translator.Instance;
        LastSyncText = _sync.LastSuccess is { } when
            ? t.Get("Calendar.LastSync", when.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), _sync.Snapshot()?.Events.Count ?? 0)
            : t.Get("Calendar.NeverSynced");
    }
}

/// <summary>One account card: its client id, its state, and connect / disconnect.</summary>
public sealed partial class CalendarAccountViewModel : ObservableObject
{
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);

    private readonly ICalendarSource _source;
    private readonly CalendarSyncService _sync;
    private readonly ILogger _log;
    private readonly Action<string> _saveClientId;

    public CalendarAccountViewModel(ICalendarSource source, CalendarSyncService sync, ILogger log, string clientId, Action<string> saveClientId)
    {
        _source = source;
        _sync = sync;
        _log = log;
        _clientId = clientId;
        _saveClientId = saveClientId;
    }

    [ObservableProperty] private string _clientId;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _canConnect;
    [ObservableProperty] private bool _canDisconnect;
    [ObservableProperty] private string _connectText = "";
    [ObservableProperty] private string? _error;

    partial void OnClientIdChanged(string value) => _saveClientId(value);

    /// <summary>
    /// Opens the browser and waits for the sign-in (cancellable, at most five minutes), then syncs.
    /// Only the exception type is logged: the message may carry details of the OAuth exchange.
    /// </summary>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task Connect(CancellationToken ct)
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(ClientId))
        {
            Error = Translator.Instance.Get("Calendar.Error.MissingClient");
            return;
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SignInTimeout);
        try
        {
            await _source.ConnectAsync(timeout.Token).WaitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (InvalidOperationException ex) when (ex.Message == "Calendar.Error.MissingClient")
        {
            Error = Translator.Instance.Get(ex.Message);
            return;
        }
        catch (CalendarConnectException ex)
        {
            _log.LogWarning("Calendar: sign-in to {Source} was refused ({Detail})", _source.Id, ex.Detail);
            Error = Translator.Instance.Get(ex.Key);
            return;
        }
        catch (Exception ex)
        {
            _log.LogWarning("Calendar: sign-in to {Source} failed ({Error})", _source.Id, ex.GetType().Name);
            Error = Translator.Instance.Get("Calendar.Error.Connect");
            return;
        }
        Refresh();
        await _sync.SyncAsync();
    }

    [RelayCommand]
    private async Task Disconnect()
    {
        Error = null;
        await _sync.DisconnectAsync(_source.Id);
        Refresh();
    }

    public void Refresh()
    {
        var t = Translator.Instance;
        var link = _source.Link;
        StatusText = link switch
        {
            CalendarLink.Linked => t.Get("Calendar.State.Linked", _source.Account),
            CalendarLink.NeedsLogin => t.Get("Calendar.State.NeedsLogin"),
            _ => t.Get("Calendar.State.NotLinked"),
        };
        CanConnect = link != CalendarLink.Linked;
        CanDisconnect = link != CalendarLink.NotLinked;
        ConnectText = t.Get(link == CalendarLink.NeedsLogin ? "Calendar.Button.SignInAgain" : "Calendar.Button.Connect");
    }
}

/// <summary>One CalDAV account in the list: its name, its state and a remove button.</summary>
public sealed partial class CalDavAccountItem(CalDavAccount account, string status, Func<string, Task> remove) : ObservableObject
{
    public string Id { get; } = account.Id;
    public string Title { get; } = account.Name.Length > 0 ? account.Name : account.Username;
    public string Description { get; } = $"{account.Username} · {account.ServerUrl}";
    public string Status { get; } = status;

    [RelayCommand]
    private Task Remove() => remove(Id);
}

/// <summary>The CalDAV block: the accounts added so far (any number) and the form that adds one more.</summary>
public sealed partial class CalDavSectionViewModel : ObservableObject
{
    private readonly CalDavCalendarSource? _source;
    private readonly CalendarSyncService _sync;
    private readonly ILogger _log;

    public CalDavSectionViewModel(CalDavCalendarSource? source, CalendarSyncService sync, ILogger log)
    {
        _source = source;
        _sync = sync;
        _log = log;
    }

    public ObservableCollection<CalDavAccountItem> Accounts { get; } = [];

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _serverUrl = "";
    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string? _error;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd))]
    private bool _isAdding;
    [ObservableProperty] private bool _hasAccounts;

    public bool CanAdd => !IsAdding;

    /// <summary>
    /// Checks the login against the server, saves the account and syncs. The password comes from the PasswordBox, which cannot be bound.
    /// Returns true when the account was added, so the form can clear itself. Only the failure kind is logged, never the address or login.
    /// </summary>
    public async Task<bool> AddAsync(string password)
    {
        if (_source is null || IsAdding)
            return false;
        Error = null;
        IsAdding = true;
        try
        {
            await _source.AddAccountAsync(Name, ServerUrl, Username, password, CancellationToken.None);
        }
        catch (CalendarConnectException ex)
        {
            _log.LogWarning("Calendar: adding a CalDAV account failed ({Detail})", ex.Detail);
            Error = Translator.Instance.Get(ex.Key);
            return false;
        }
        catch (Exception ex)
        {
            _log.LogWarning("Calendar: adding a CalDAV account failed ({Error})", ex.GetType().Name);
            Error = Translator.Instance.Get("Calendar.Error.CalDavServer");
            return false;
        }
        finally
        {
            IsAdding = false;
        }
        Name = ServerUrl = Username = "";
        Refresh();
        await _sync.SyncAsync();
        return true;
    }

    private async Task RemoveAsync(string id)
    {
        if (_source is null)
            return;
        Error = null;
        if (_source.Accounts.Count <= 1)
            await _sync.DisconnectAsync(_source.Id);   // the last one: also drops the cached events and tells the Pi
        else
        {
            _source.RemoveAccount(id);
            await _sync.SyncAsync();
        }
        Refresh();
    }

    public void Refresh()
    {
        if (_source is null)
            return;
        var t = Translator.Instance;
        var items = _source.Accounts.Select(a => new CalDavAccountItem(a, _source.LinkOf(a.Id) == CalendarLink.NeedsLogin
            ? t.Get("Calendar.State.NeedsLogin") : t.Get("Calendar.State.Linked", a.Username), RemoveAsync)).ToList();
        Accounts.Clear();
        foreach (var item in items)
            Accounts.Add(item);
        HasAccounts = items.Count > 0;
    }
}
