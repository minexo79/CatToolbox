using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot.Tests;

public sealed class WeatherClientTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, Uri Uri, string? Auth, string Body)> Calls { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(),
                request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return respond(request);
        }
    }

    private sealed class Settings : IRiserbotSettingsStore
    {
        public RiserbotSettings Current { get; set; } = new() { Host = "pi.test", Port = 8123 };
        public string Token => "token-12345";
        public event EventHandler? Changed { add { } remove { } }
        public void Update(RiserbotSettings settings) => Current = settings;
        public bool SetToken(string token) => true;
    }

    private static Handler Answer(HttpStatusCode code, string body = "{}") =>
        new(_ => new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    private static PiWeatherClient Client(Handler handler) => new(new Settings(), new HttpClient(handler));

    [Fact]
    public async Task Get_reads_the_weather_keys_with_the_bearer_token()
    {
        var h = Answer(HttpStatusCode.OK, """{"values":{"weather.units":"imperial","weather.interval":30,"weather.city":"Taipei","weather.lat":25.033,"weather.lon":121.565,"weather.apiKeySet":false,"other.key":1}}""");
        var (status, values) = await Client(h).GetAsync();
        Assert.Equal(PiStatus.Ok, status);
        Assert.Equal(new WeatherValues("imperial", 30, "Taipei", 25.033, 121.565), values);
        Assert.Equal((HttpMethod.Get, new Uri("http://pi.test:8123/api/config"), "Bearer token-12345", ""), h.Calls.Single());
    }

    [Fact]
    public async Task The_body_holds_the_chinese_city_as_raw_utf8()
    {
        var h = Answer(HttpStatusCode.OK);
        Assert.Equal(PiStatus.Ok, await Client(h).SetPlaceAsync("臺中市", 24.147, 120.673));
        Assert.Equal("""{"values":{"weather.city":"臺中市","weather.lat":24.147,"weather.lon":120.673}}""", h.Calls.Single().Body);
        Assert.DoesNotContain("\\u", h.Calls.Single().Body);
    }

    [Theory]
    [InlineData(21, 0, 21)]   // 63 bytes: fits
    [InlineData(30, 0, 21)]   // cut at a character boundary
    public void A_city_is_cut_to_63_bytes(int chars, int _, int kept) =>
        Assert.Equal(new string('臺', kept), PiWeatherClient.TruncateCity(new string('臺', chars)));

    [Fact]
    public void An_emoji_at_the_limit_is_not_split() =>
        Assert.Equal(new string('a', 61), PiWeatherClient.TruncateCity(new string('a', 61) + "🌧"));

    [Fact]
    public async Task A_long_city_is_truncated_before_it_is_sent()
    {
        var h = Answer(HttpStatusCode.OK);
        await Client(h).SetPlaceAsync(new string('臺', 40), 1, 2);
        Assert.Equal(new string('臺', 21), (string?)JsonNode.Parse(h.Calls.Single().Body)!["values"]!["weather.city"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, PiStatus.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest, PiStatus.BadArgs)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, PiStatus.BadArgs)]
    [InlineData(HttpStatusCode.InternalServerError, PiStatus.Unreachable)]
    public async Task Http_answers_map_to_a_status(HttpStatusCode code, PiStatus expected)
    {
        Assert.Equal(expected, await Client(Answer(code)).SetAsync("weather.units", "metric"));
        Assert.Equal(expected, (await Client(Answer(code)).GetAsync()).Status);
    }

    [Fact]
    public async Task No_connection_is_unreachable() =>
        Assert.Equal(PiStatus.Unreachable, await Client(new Handler(_ => throw new HttpRequestException("refused"))).SetAsync("weather.interval", 15));

    [Fact]
    public async Task A_timeout_is_unreachable() =>
        Assert.Equal(PiStatus.Unreachable, (await Client(new Handler(_ => throw new TaskCanceledException())).GetAsync()).Status);

    /// <summary>Answers like Open-Meteo: exact names only, and no "results" key at all when nothing matches.</summary>
    private static Handler OpenMeteo(Dictionary<string, string> byName) => new(request =>
    {
        var name = Uri.UnescapeDataString(request.RequestUri!.Query.TrimStart('?').Split('&').Single(p => p.StartsWith("name="))[5..]);
        var body = byName.TryGetValue(name, out var results) ? $$"""{"results":[{{results}}]}""" : """{"generationtime_ms":0.1}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    });

    private static Task<(PiStatus Status, IReadOnlyList<GeoPlace> Places)> Search(Handler h, string name, string language = "zh") =>
        new GeocodingClient(new HttpClient(h)).SearchAsync(name, language);

    [Fact]
    public async Task Geocoding_asks_open_meteo_without_any_key()
    {
        var h = OpenMeteo([]);
        await Search(h, "New York", "en");
        Assert.Equal("https://geocoding-api.open-meteo.com/v1/search?name=New%20York&count=5&language=en&format=json", h.Calls.Single().Uri.AbsoluteUri);
        Assert.Null(h.Calls.Single().Auth);
    }

    [Fact]
    public async Task A_result_shows_its_name_region_and_country()
    {
        var h = OpenMeteo(new() { ["Taichung"] = """{"id":1,"name":"Taichung","latitude":24.1469,"longitude":120.6839,"country":"Taiwan","admin1":"Taiwan","admin2":"Taichung City"}""" });
        var result = await Search(h, "Taichung", "en");
        Assert.Equal(PiStatus.Ok, result.Status);
        Assert.Equal([new GeoPlace("Taichung", "Taichung City", "Taiwan", 24.1469, 120.6839)], result.Places);
        Assert.Equal("Taichung, Taichung City, Taiwan", result.Places[0].Display);
    }

    [Fact]
    public async Task Without_admin2_the_region_is_admin1_and_a_region_equal_to_the_name_is_not_repeated()
    {
        var h = OpenMeteo(new() { ["X"] = """{"id":1,"name":"X","latitude":1,"longitude":2,"country":"JP","admin1":"Kanto"},{"id":2,"name":"X","latitude":3,"longitude":4,"country":"JP","admin2":"X"}""" });
        Assert.Equal(["X, Kanto, JP", "X, JP"], (await Search(h, "X", "en")).Places.Select(p => p.Display));
    }

    [Theory]
    [InlineData("臺中", "臺中市")]   // no suffix
    [InlineData("台中", "臺中市")]   // no suffix, other spelling
    [InlineData("台中市", "臺中市")] // indexed under 臺 only
    [InlineData("臺北市", "台北市")] // indexed under 台 only
    [InlineData("高雄", "高雄市")]
    public async Task A_chinese_name_is_found_with_or_without_the_suffix_and_in_either_spelling(string typed, string indexed)
    {
        var h = OpenMeteo(new() { [indexed] = $$"""{"id":1,"name":"{{indexed}}","latitude":1,"longitude":2,"population":1000}""" });
        Assert.Equal([indexed], (await Search(h, typed)).Places.Select(p => p.Name));
    }

    [Fact]
    public async Task Results_of_all_spellings_are_merged_once_each_with_the_largest_place_first()
    {
        var city = """{"id":2,"name":"高雄市","latitude":22.6,"longitude":120.3,"population":2737660}""";
        var h = OpenMeteo(new() { ["高雄"] = """{"id":1,"name":"高雄","latitude":31.3,"longitude":105.3},""" + city, ["高雄市"] = city });
        Assert.Equal(["高雄市", "高雄"], (await Search(h, "高雄")).Places.Select(p => p.Name));
    }

    [Fact]
    public async Task No_match_is_an_empty_list()
    {
        var result = await Search(OpenMeteo([]), "zzzz", "en");
        Assert.Equal(PiStatus.Ok, result.Status);
        Assert.Empty(result.Places);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Geocoding_failures_are_unreachable(HttpStatusCode code) =>
        Assert.Equal(PiStatus.Unreachable, (await Search(Answer(code), "a", "en")).Status);

    [Fact]
    public async Task One_spelling_failing_does_not_lose_the_others()
    {
        var h = new Handler(r => r.RequestUri!.AbsoluteUri.Contains(Uri.EscapeDataString("高雄市"))
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"results":[{"id":2,"name":"高雄市","latitude":1,"longitude":2}]}""") }
            : new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var result = await Search(h, "高雄");
        Assert.Equal(PiStatus.Ok, result.Status);
        Assert.Equal(["高雄市"], result.Places.Select(p => p.Name));
    }
}
