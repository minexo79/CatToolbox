using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Weather;
using CatToolBox.Riserbot;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// The weather settings page. The app owns the values:
///   a field changed → saved here at once, then sent to the Pi; what it cannot take now stays pending
///   the Pi is back  → FlushPendingAsync sends what is pending
///   first load      → what the Pi already had is taken over, unless a place was entered here
/// The city search uses Open-Meteo, which needs no API key.
/// </summary>
public sealed partial class WeatherViewModel : ObservableObject
{
    private const string CityKey = "weather.city", LatKey = "weather.lat", LonKey = "weather.lon",
        UnitsKey = "weather.units", IntervalKey = "weather.interval";

    private readonly PiWeatherClient _pi;
    private readonly GeocodingClient _geo;
    private readonly ISettingsService _settings;
    private string? _stateKey;
    private bool _loading;
    private int _edits;

    public WeatherViewModel(PiWeatherClient pi, GeocodingClient geo, ISettingsService settings)
    {
        _pi = pi;
        _geo = geo;
        _settings = settings;
        Translator.Instance.LanguageChanged += (_, _) => OnPropertyChanged(nameof(StatusText));
        ShowSaved();
    }

    public IReadOnlyList<int> Intervals { get; } = [5, 15, 30, 60];
    public ObservableCollection<GeoPlace> Places { get; } = [];

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _city = "";
    [ObservableProperty] private string _latText = "";
    [ObservableProperty] private string _lonText = "";
    [ObservableProperty] private string _units = "metric";
    [ObservableProperty] private int _interval = 15;

    public string StatusText => _stateKey is null ? "" : Translator.Instance.Get(_stateKey);
    /// <summary>The last request started by a property change; tests wait for it.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    private WeatherSettings Saved => _settings.Current.Weather;

    /// <summary>Takes over what the Pi has, once. Afterwards the Pi is not asked again.</summary>
    public async Task LoadAsync()
    {
        if (Saved.Imported)
            return;
        var edits = _edits;
        var (status, values) = await _pi.GetAsync();
        if (values is null)
        {
            if (_pi.IsEnabled)
                Show(status);
            return;
        }

        var saved = Saved;
        // What the user changed here stays theirs; everything else comes from the Pi.
        var take = edits == _edits && !saved.HasPlace;
        bool Mine(string key) => saved.PendingKeys.Contains(key);
        Save(take
            ? saved with
            {
                City = Mine(CityKey) ? saved.City : values.City,
                Lat = Mine(LatKey) ? saved.Lat : values.Lat,
                Lon = Mine(LonKey) ? saved.Lon : values.Lon,
                Units = Mine(UnitsKey) ? saved.Units : values.Units,
                IntervalMinutes = Mine(IntervalKey) ? saved.IntervalMinutes : values.Interval,
                Imported = true,
            }
            : saved with { Imported = true });
        ShowSaved();
        State(null);
    }

    /// <summary>Sends what the Pi has not accepted yet.</summary>
    public async Task FlushPendingAsync()
    {
        var sent = Saved;
        if (sent.PendingKeys.Count == 0)
            return;
        var values = new JsonObject();
        foreach (var key in sent.PendingKeys)
            values[key] = Value(sent, key);
        var status = await _pi.SetManyAsync(values);
        Settle(status, sent, sent.PendingKeys);
    }

    partial void OnUnitsChanged(string value)
    {
        if (!_loading && value is "metric" or "imperial")
            Change(s => s with { Units = value }, UnitsKey);
    }

    partial void OnIntervalChanged(int value)
    {
        if (!_loading)
            Change(s => s with { IntervalMinutes = value }, IntervalKey);
    }

    partial void OnCityChanged(string value)
    {
        if (!_loading)
            Change(s => s with { City = PiWeatherClient.TruncateCity(value) }, CityKey);
    }

    partial void OnLatTextChanged(string value)
    {
        if (!_loading)
            ChangeCoordinate(value, 90, (s, v) => s with { Lat = v }, LatKey);
    }

    partial void OnLonTextChanged(string value)
    {
        if (!_loading)
            ChangeCoordinate(value, 180, (s, v) => s with { Lon = v }, LonKey);
    }

    [RelayCommand]
    private async Task Search()
    {
        Places.Clear();
        if (string.IsNullOrWhiteSpace(Query))
            return;
        State("Weather.State.Searching");
        var language = Translator.Instance.Get("Weather.GeoLanguage");
        var (status, places) = await _geo.SearchAsync(Query.Trim(), language);
        foreach (var place in places)
            Places.Add(place);
        State(status != PiStatus.Ok ? "Weather.State.SearchFailed" : places.Count == 0 ? "Weather.State.NoResults" : null);
    }

    [RelayCommand]
    private async Task Pick(GeoPlace? place)
    {
        if (place is null)
            return;
        Places.Clear();
        Query = "";
        Change(s => s with { City = PiWeatherClient.TruncateCity(place.Name), Lat = place.Lat, Lon = place.Lon }, CityKey, LatKey, LonKey);
        ShowSaved();
        await Pending;
    }

    private void ChangeCoordinate(string text, double limit, Func<WeatherSettings, double, WeatherSettings> apply, string key)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && Math.Abs(value) <= limit)
            Change(s => apply(s, value), key);
        else
            State("Weather.State.BadArgs");
    }

    private void Change(Func<WeatherSettings, WeatherSettings> apply, params string[] keys)
    {
        _edits++;
        var next = apply(Saved);
        next = next with { PendingKeys = [.. next.PendingKeys.Union(keys)] };
        Save(next);
        Pending = SendAsync(next, keys);
    }

    private async Task SendAsync(WeatherSettings sent, string[] keys)
    {
        State("Weather.State.Saving");
        var values = new JsonObject();
        foreach (var key in keys)
            values[key] = Value(sent, key);
        Settle(await _pi.SetManyAsync(values), sent, keys);
    }

    /// <summary>Accepted and refused values stop being pending, unless they were changed again meanwhile.</summary>
    private void Settle(PiStatus status, WeatherSettings sent, IReadOnlyList<string> keys)
    {
        if (status is PiStatus.Ok or PiStatus.BadArgs)
        {
            var saved = Saved;
            Save(saved with { PendingKeys = [.. saved.PendingKeys.Where(k => !keys.Contains(k) || !Same(saved, sent, k))] });
        }

        if (status is PiStatus.Unreachable or PiStatus.Unauthorized && !_pi.IsEnabled)
            State("Weather.State.Saved");
        else if (status == PiStatus.Unreachable)
            State("Weather.State.NotSent");
        else
            Show(status);
    }

    private static bool Same(WeatherSettings a, WeatherSettings b, string key) => Value(a, key).ToJsonString() == Value(b, key).ToJsonString();

    private static JsonNode Value(WeatherSettings s, string key) => key switch
    {
        CityKey => JsonValue.Create(s.City),
        LatKey => JsonValue.Create(s.Lat),
        LonKey => JsonValue.Create(s.Lon),
        UnitsKey => JsonValue.Create(s.Units),
        _ => JsonValue.Create(s.IntervalMinutes),
    };

    private void Save(WeatherSettings weather) => _settings.Update(_settings.Current with { Weather = weather });

    private void ShowSaved()
    {
        var saved = Saved;
        _loading = true;
        try
        {
            City = saved.City;
            LatText = saved.HasPlace ? Number(saved.Lat) : "";
            LonText = saved.HasPlace ? Number(saved.Lon) : "";
            Units = saved.Units;
            Interval = saved.IntervalMinutes;
        }
        finally
        {
            _loading = false;
        }
    }

    private void Show(PiStatus status) => State(status switch
    {
        PiStatus.Ok => "Weather.State.Saved",
        PiStatus.Unauthorized => "Weather.State.Unauthorized",
        PiStatus.BadArgs => "Weather.State.BadArgs",
        _ => "Weather.State.Unreachable",
    });

    private void State(string? key)
    {
        _stateKey = key;
        OnPropertyChanged(nameof(StatusText));
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);
}
