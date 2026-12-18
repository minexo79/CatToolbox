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

/// <summary>The calendar tab of the RiserBot page: the two accounts, the sync interval and the last result.</summary>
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
        _intervalMinutes = settings.Current.Calendar.SyncIntervalMinutes;
        _hasGoogleSecret = secrets.Get(GoogleCalendarSource.ClientSecretName).Length > 0;
        sync.Attempted += (_, _) => ui.Post(Refresh);
        sync.Changed += (_, _) => ui.Post(Refresh);
        Translator.Instance.LanguageChanged += (_, _) => Refresh();
        Refresh();
    }

    public CalendarAccountViewModel Google { get; }
    public CalendarAccountViewModel Outlook { get; }
    public IReadOnlyList<int> Intervals => CalendarSettings.Intervals;

    /// <summary>Gets the merged events in the current preview, in the same order as the Pi receives them.</summary>
    public IReadOnlyList<CalendarEvent> Events
    {
        get;
        private set => SetProperty(ref field, value);
    } = [];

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
        var t = Translator.Instance;
        Events = _sync.Snapshot()?.Events ?? [];
        LastSyncText = _sync.LastSuccess is { } when
            ? t.Get("Calendar.LastSync", when.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), Events.Count)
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
