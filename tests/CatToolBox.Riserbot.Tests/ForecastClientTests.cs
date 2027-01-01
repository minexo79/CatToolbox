using System.Net;
using System.Text;

namespace CatToolBox.Riserbot.Tests;

public sealed class ForecastClientTests
{
    private sealed class Handler(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public Uri? Asked { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked = request.RequestUri;
            return Task.FromResult(answer());
        }
    }

    private static Handler Answering(HttpStatusCode code, string body) =>
        new(() => new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    private const string Good = """{"current":{"temperature_2m":23.4,"apparent_temperature":25.1,"relative_humidity_2m":70,"weather_code":61}}""";

    [Theory]
    [InlineData(0, WeatherCondition.Clear)]
    [InlineData(1, WeatherCondition.Partly)]
    [InlineData(2, WeatherCondition.Partly)]
    [InlineData(3, WeatherCondition.Cloudy)]
    [InlineData(45, WeatherCondition.Fog)]
    [InlineData(48, WeatherCondition.Fog)]
    [InlineData(51, WeatherCondition.Rain)]
    [InlineData(67, WeatherCondition.Rain)]
    [InlineData(80, WeatherCondition.Rain)]
    [InlineData(82, WeatherCondition.Rain)]
    [InlineData(71, WeatherCondition.Snow)]
    [InlineData(77, WeatherCondition.Snow)]
    [InlineData(85, WeatherCondition.Snow)]
    [InlineData(86, WeatherCondition.Snow)]
    [InlineData(95, WeatherCondition.Storm)]
    [InlineData(99, WeatherCondition.Storm)]
    [InlineData(1234, WeatherCondition.Cloudy)]
    public void A_wmo_code_becomes_a_condition(int code, WeatherCondition expected) => Assert.Equal(expected, ForecastClient.FromWmo(code));

    [Fact]
    public async Task A_good_answer_is_read()
    {
        var handler = Answering(HttpStatusCode.OK, Good);
        var now = await new ForecastClient(new HttpClient(handler)).GetCurrentAsync(24.147, 120.673, "metric");
        Assert.Equal(new CurrentWeather(23.4, 25.1, 70, WeatherCondition.Rain), now);
        Assert.Equal("https://api.open-meteo.com/v1/forecast?latitude=24.147&longitude=120.673&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code",
            handler.Asked!.ToString());
    }

    [Fact]
    public async Task Imperial_asks_for_fahrenheit()
    {
        var handler = Answering(HttpStatusCode.OK, Good);
        await new ForecastClient(new HttpClient(handler)).GetCurrentAsync(1, 2, "imperial");
        Assert.Contains("temperature_unit=fahrenheit", handler.Asked!.Query);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"current":{}}""")]
    public async Task A_bad_answer_is_null(HttpStatusCode code, string body) =>
        Assert.Null(await new ForecastClient(new HttpClient(Answering(code, body))).GetCurrentAsync(1, 2, "metric"));

    [Fact]
    public async Task A_timeout_is_null()
    {
        var handler = new Handler(() => throw new TaskCanceledException());
        Assert.Null(await new ForecastClient(new HttpClient(handler)).GetCurrentAsync(1, 2, "metric"));
    }
}
