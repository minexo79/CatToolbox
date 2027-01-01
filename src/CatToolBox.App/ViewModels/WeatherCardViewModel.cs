using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using FontAwesome.Sharp;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Weather;
using CatToolBox.Riserbot;

namespace CatToolBox.App.ViewModels;

public enum WeatherCardState { NoPlace, Loading, Ready, Stale, Unavailable }

/// <summary>
/// The "weather now" card of the home page, for the place saved in Settings. Asked again every interval and whenever
/// the place or unit changes; a failure keeps the last numbers of the same place and says they are old.
/// </summary>
public sealed partial class WeatherCardViewModel : ObservableObject
{
    private readonly ForecastClient _forecast;
    private readonly ISettingsService _settings;
    private readonly TimeProvider _time;
    private readonly IUiDispatcher _ui;
    private readonly IMessenger _messenger;
    private (double, double, string, bool) _asked;
    private CurrentWeather? _now;
    private DateTimeOffset _updated;
    private ITimer? _timer;
    private int _interval;
    private int _version;

    public WeatherCardViewModel(ForecastClient forecast, ISettingsService settings, TimeProvider time, IUiDispatcher ui, IMessenger messenger)
    {
        _forecast = forecast;
        _settings = settings;
        _time = time;
        _ui = ui;
        _messenger = messenger;
        _asked = Key(Saved);
        State = Saved.HasPlace ? WeatherCardState.Loading : WeatherCardState.NoPlace;
        settings.Changed += (_, _) => ui.Post(OnSettingsChanged);
        Translator.Instance.LanguageChanged += (_, _) => Relabel();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasData), nameof(StateText), nameof(NeedsPlace), nameof(UpdatedText))]
    private WeatherCardState _state;

    public string City => Saved.City;
    public bool HasData => _now is not null;
    public bool NeedsPlace => State == WeatherCardState.NoPlace;
    public string TempText => _now is null ? "" : Degrees(_now.Temp);
    public string FeelsText => _now is null ? "" : Translator.Instance.Get("Weather.Card.Feels", Degrees(_now.Feels));
    public string HumidityText => _now is null ? "" : Translator.Instance.Get("Weather.Card.Humidity", _now.Humidity);
    public string ConditionText => _now is null ? "" : Translator.Instance.Get($"Weather.Condition.{_now.Condition}");

    /// <summary>In place of the numbers, when there are none.</summary>
    public string StateText => State switch
    {
        WeatherCardState.NoPlace => Translator.Instance.Get("Weather.Card.NoPlace"),
        WeatherCardState.Loading => Translator.Instance.Get("Weather.Card.Loading"),
        WeatherCardState.Unavailable => Translator.Instance.Get("Weather.Card.Unavailable"),
        _ => "",
    };

    public string UpdatedText => _now is null ? "" : Translator.Instance.Get(
        State == WeatherCardState.Stale ? "Weather.Card.Stale" : "Weather.Card.Updated",
        TimeZoneInfo.ConvertTime(_updated, _time.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture));

    public IconChar Icon => _now?.Condition switch
    {
        WeatherCondition.Clear => IconChar.Sun,
        WeatherCondition.Partly => IconChar.CloudSun,
        WeatherCondition.Rain => IconChar.CloudRain,
        WeatherCondition.Storm => IconChar.CloudBolt,
        WeatherCondition.Snow => IconChar.Snowflake,
        WeatherCondition.Fog => IconChar.Smog,
        _ => IconChar.Cloud,
    };

    /// <summary>The last request started on its own (timer, changed settings); tests wait for it.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    private WeatherSettings Saved => _settings.Current.Weather;

    /// <summary>Starts asking now and every interval. Not called in smoke runs, which stay off the network.</summary>
    public void Start()
    {
        _interval = Saved.IntervalMinutes;
        var period = TimeSpan.FromMinutes(_interval);
        _timer = _time.CreateTimer(_ => _ui.Post(() => Pending = RefreshAsync()), null, period, period);
        Pending = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        var saved = Saved;
        var version = ++_version;
        if (!saved.HasPlace)
        {
            Show(null, WeatherCardState.NoPlace);
            return;
        }

        if (_now is null)
            State = WeatherCardState.Loading;
        var now = await _forecast.GetCurrentAsync(saved.Lat, saved.Lon, saved.Units);
        if (version != _version)
            return;   // a newer request is on its way

        if (now is not null)
        {
            _updated = _time.GetUtcNow();
            Show(now, WeatherCardState.Ready);
        }
        else
        {
            Show(_now, _now is null ? WeatherCardState.Unavailable : WeatherCardState.Stale);
        }
    }

    [RelayCommand]
    private void OpenSettings() => _messenger.Send(new NavigateRequest(AppPage.Settings, SettingsTab: SettingsPageViewModel.WeatherTab));

    private static (double, double, string, bool) Key(WeatherSettings s) => (s.Lat, s.Lon, s.Units, s.HasPlace);

    private void OnSettingsChanged()
    {
        OnPropertyChanged(nameof(City));
        if (_timer is not null && _interval != Saved.IntervalMinutes)
        {
            _interval = Saved.IntervalMinutes;
            _timer.Change(TimeSpan.FromMinutes(_interval), TimeSpan.FromMinutes(_interval));
        }

        if (Key(Saved) == _asked)
            return;
        _asked = Key(Saved);
        Show(null, Saved.HasPlace ? WeatherCardState.Loading : WeatherCardState.NoPlace);   // old numbers belong to the old place
        Pending = RefreshAsync();
    }

    private void Show(CurrentWeather? now, WeatherCardState state)
    {
        _now = now;
        State = state;
        Relabel();
    }

    private void Relabel() => OnPropertyChanged(string.Empty);

    private string Degrees(double value) =>
        Math.Round(value, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture) + (Saved.Units == "imperial" ? "°F" : "°C");
}
