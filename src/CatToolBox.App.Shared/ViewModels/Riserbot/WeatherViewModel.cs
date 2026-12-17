using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.Riserbot;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// The weather tab: the Pi's weather settings, edited here.
///   tab shown       → LoadAsync: GET; what the Pi has is what is shown; no answer → fields disabled
///   a field changed → POST that one key at once (a search result: city + lat + lon together)
/// The city search uses Open-Meteo, which needs no API key.
/// </summary>
public sealed partial class WeatherViewModel : ObservableObject
{
    private readonly PiWeatherClient _pi;
    private readonly GeocodingClient _geo;
    private string? _stateKey;
    private bool _loading;

    public WeatherViewModel(PiWeatherClient pi, GeocodingClient geo)
    {
        _pi = pi;
        _geo = geo;
        Translator.Instance.LanguageChanged += (_, _) => OnPropertyChanged(nameof(StatusText));
    }

    public IReadOnlyList<int> Intervals { get; } = [5, 15, 30, 60];
    public ObservableCollection<GeoPlace> Places { get; } = [];

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _city = "";
    [ObservableProperty] private string _latText = "";
    [ObservableProperty] private string _lonText = "";
    [ObservableProperty] private string _units = "metric";
    [ObservableProperty] private int _interval = 15;

    public string StatusText => _stateKey is null ? "" : Translator.Instance.Get(_stateKey);
    /// <summary>The last request started by a property change; tests wait for it.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    public async Task LoadAsync()
    {
        var (status, values) = await _pi.GetAsync();
        IsConnected = status == PiStatus.Ok;
        if (values is null)
        {
            Show(status);
            return;
        }
        _loading = true;
        try
        {
            City = values.City;
            LatText = Number(values.Lat);
            LonText = Number(values.Lon);
            Units = values.Units;
            Interval = values.Interval;
        }
        finally
        {
            _loading = false;
        }
        State(null);
    }

    partial void OnUnitsChanged(string value)
    {
        if (!_loading && value is "metric" or "imperial")
            Send("weather.units", value);
    }

    partial void OnIntervalChanged(int value)
    {
        if (!_loading)
            Send("weather.interval", value);
    }

    partial void OnCityChanged(string value)
    {
        if (!_loading)
            Send("weather.city", PiWeatherClient.TruncateCity(value));
    }

    partial void OnLatTextChanged(string value)
    {
        if (!_loading)
            SendCoordinate("weather.lat", value, 90);
    }

    partial void OnLonTextChanged(string value)
    {
        if (!_loading)
            SendCoordinate("weather.lon", value, 180);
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
        State("Weather.State.Saving");
        var status = await _pi.SetPlaceAsync(place.Name, place.Lat, place.Lon);
        if (status == PiStatus.Ok)
        {
            _loading = true;
            City = PiWeatherClient.TruncateCity(place.Name);
            LatText = Number(place.Lat);
            LonText = Number(place.Lon);
            _loading = false;
            Places.Clear();
            Query = "";
        }
        Show(status);
    }

    private void SendCoordinate(string key, string text, double limit)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && Math.Abs(value) <= limit)
            Send(key, value);
        else
            State("Weather.State.BadArgs");
    }

    private void Send(string key, JsonNode value) => Pending = SendAsync(key, value);

    private async Task SendAsync(string key, JsonNode value)
    {
        State("Weather.State.Saving");
        Show(await _pi.SetAsync(key, value));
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
