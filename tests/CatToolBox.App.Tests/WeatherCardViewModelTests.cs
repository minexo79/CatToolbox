using System.Net;
using System.Net.Http;
using System.Text;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Time.Testing;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Weather;
using CatToolBox.Riserbot;

namespace CatToolBox.App.Tests;

public sealed class WeatherCardViewModelTests
{
    private sealed class Handler : HttpMessageHandler
    {
        public bool Fail { get; set; }
        public int Asked { get; private set; }
        /// <summary>When set, the next request waits for it.</summary>
        public TaskCompletionSource? Hold { get; set; }
        public double Temp { get; set; } = 23.4;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked++;
            var temp = Temp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var fail = Fail;
            if (Hold is { } hold)
            {
                Hold = null;
                await hold.Task;
            }

            return new HttpResponseMessage(fail ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
            {
                Content = new StringContent("{\"current\":{\"temperature_2m\":" + temp + ",\"apparent_temperature\":25.1,\"relative_humidity_2m\":70,\"weather_code\":0}}", Encoding.UTF8, "application/json"),
            };
        }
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

        public void Place(string city, double lat) =>
            Update(Current with { Weather = Current.Weather with { City = city, Lat = lat, Lon = 120 } });
    }

    private readonly Handler _http = new();
    private readonly Settings _settings = new();
    private readonly FakeTimeProvider _time = new();
    private readonly WeakReferenceMessenger _messenger = new();

    private WeatherCardViewModel Create() =>
        new(new ForecastClient(new HttpClient(_http)), _settings, _time, new ImmediateDispatcher(), _messenger);

    [Fact]
    public async Task No_place_asks_for_one()
    {
        var sut = Create();
        await sut.RefreshAsync();
        Assert.Equal(WeatherCardState.NoPlace, sut.State);
        Assert.Equal(0, _http.Asked);
    }

    [Fact]
    public async Task A_city_name_without_coordinates_is_no_place()
    {
        _settings.Update(_settings.Current with { Weather = _settings.Current.Weather with { City = "Taichung" } });
        var sut = Create();
        await sut.RefreshAsync();
        Assert.Equal(WeatherCardState.NoPlace, sut.State);
        Assert.Equal(0, _http.Asked);
    }

    [Fact]
    public async Task Success_is_ready()
    {
        _settings.Place("Taichung", 24);
        var sut = Create();
        await sut.RefreshAsync();
        Assert.Equal((WeatherCardState.Ready, "Taichung", "23°C"), (sut.State, sut.City, sut.TempText));
        Assert.Equal(Translator.Instance.Get("Weather.Condition.Clear"), sut.ConditionText);
    }

    [Fact]
    public async Task Failure_after_success_is_stale_and_keeps_numbers()
    {
        _settings.Place("Taichung", 24);
        var sut = Create();
        await sut.RefreshAsync();
        _http.Fail = true;
        await sut.RefreshAsync();
        Assert.Equal((WeatherCardState.Stale, "23°C"), (sut.State, sut.TempText));
    }

    [Fact]
    public async Task Failure_without_data_is_unavailable()
    {
        _settings.Place("Taichung", 24);
        _http.Fail = true;
        var sut = Create();
        await sut.RefreshAsync();
        Assert.Equal(WeatherCardState.Unavailable, sut.State);
    }

    [Fact]
    public async Task Changing_place_then_failing_drops_old_numbers()
    {
        _settings.Place("Taichung", 24);
        var sut = Create();
        await sut.RefreshAsync();
        _http.Fail = true;
        _settings.Place("Tainan", 23);
        await sut.Pending;
        Assert.Equal((WeatherCardState.Unavailable, "", "Tainan"), (sut.State, sut.TempText, sut.City));
    }

    [Fact]
    public async Task Late_reply_for_old_place_is_ignored()
    {
        _settings.Place("Taichung", 24);
        var sut = Create();
        var hold = new TaskCompletionSource();
        _http.Hold = hold;
        var old = sut.RefreshAsync();
        _http.Temp = 30;
        _settings.Place("Tainan", 23);
        await sut.Pending;
        hold.SetResult();
        await old;
        Assert.Equal("30°C", sut.TempText);
    }

    [Fact]
    public async Task Refreshes_after_the_interval()
    {
        _settings.Place("Taichung", 24);
        var sut = Create();
        sut.Start();
        await sut.Pending;
        var asked = _http.Asked;
        _time.Advance(TimeSpan.FromMinutes(15));
        await sut.Pending;
        Assert.Equal(asked + 1, _http.Asked);
    }

    [Fact]
    public void Open_settings_goes_to_weather_tab()
    {
        NavigateRequest? sent = null;
        _messenger.Register<NavigateRequest>(this, (_, m) => sent = m);
        Create().OpenSettingsCommand.Execute(null);
        Assert.Equal(new NavigateRequest(AppPage.Settings, SettingsTab: SettingsPageViewModel.WeatherTab), sent);
    }
}
