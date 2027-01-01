using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot;

public enum PiStatus { Ok, Unauthorized, BadArgs, Unreachable }

/// <summary>The weather settings as the Pi has them.</summary>
public sealed record WeatherValues(string Units, int Interval, string City, double Lat, double Lon);

/// <summary>
/// The <c>weather.*</c> part of riserbotd's /api/config, with the host, port and token of the RiserBot settings.
/// Every call answers with a <see cref="PiStatus"/> instead of throwing; a refused POST changed nothing on the Pi.
/// </summary>
public sealed class PiWeatherClient(IRiserbotSettingsStore settings, HttpClient http)
{
    public const int MaxTextBytes = 63;

    /// <summary>False when the user does not use a RiserBot: nothing to warn about if it does not answer.</summary>
    public bool IsEnabled => settings.Current.Enabled;

    public async Task<(PiStatus Status, WeatherValues? Values)> GetAsync(CancellationToken ct = default)
    {
        var (status, body) = await SendAsync(HttpMethod.Get, null, ct);
        if (status != PiStatus.Ok)
            return (status, null);
        try
        {
            var v = JsonNode.Parse(body)!["values"]!;
            return (PiStatus.Ok, new WeatherValues(
                (string?)v["weather.units"] ?? "metric", (int?)v["weather.interval"] ?? 15, (string?)v["weather.city"] ?? "",
                (double?)v["weather.lat"] ?? 0, (double?)v["weather.lon"] ?? 0));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or NullReferenceException)
        {
            return (PiStatus.Unreachable, null);   // something answered, but it is not riserbotd
        }
    }

    public Task<PiStatus> SetAsync(string key, JsonNode value, CancellationToken ct = default) =>
        PostAsync(new JsonObject { [key] = value }, ct);

    public Task<PiStatus> SetManyAsync(JsonObject values, CancellationToken ct = default) => PostAsync(values, ct);

    public Task<PiStatus> SetPlaceAsync(string city, double lat, double lon, CancellationToken ct = default) =>
        PostAsync(new JsonObject { ["weather.city"] = TruncateCity(city), ["weather.lat"] = lat, ["weather.lon"] = lon }, ct);

    /// <summary>At most 63 bytes of UTF-8, cut between characters.</summary>
    public static string TruncateCity(string city)
    {
        var bytes = 0;
        var length = 0;
        foreach (var rune in city.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > MaxTextBytes)
                break;
            bytes += rune.Utf8SequenceLength;
            length += rune.Utf16SequenceLength;
        }
        return city[..length];
    }

    private async Task<PiStatus> PostAsync(JsonObject values, CancellationToken ct) =>
        (await SendAsync(HttpMethod.Post, new JsonObject { ["values"] = values }, ct)).Status;

    private async Task<(PiStatus Status, string Body)> SendAsync(HttpMethod method, JsonObject? body, CancellationToken ct)
    {
        var s = settings.Current;
        if (s.AgentUri is not { } agent)
            return (PiStatus.Unreachable, "");
        if (!RiserbotSettings.IsValidToken(settings.Token))
            return (PiStatus.Unauthorized, "");
        using var request = new HttpRequestMessage(method, new UriBuilder("http", agent.Host, s.Port, "/api/config").Uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
        if (body is not null)
            request.Content = new StringContent(WireJson.ToWire(body), Encoding.UTF8, "application/json");
        try
        {
            using var response = await http.SendAsync(request, ct);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => (PiStatus.Ok, await response.Content.ReadAsStringAsync(ct)),
                HttpStatusCode.Unauthorized => (PiStatus.Unauthorized, ""),
                HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge => (PiStatus.BadArgs, ""),
                _ => (PiStatus.Unreachable, ""),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return (PiStatus.Unreachable, "");
        }
    }
}

public sealed record GeoPlace(string Name, string Region, string Country, double Lat, double Lon)
{
    public string Display => string.Join(", ", new[] { Name, Region == Name ? "" : Region, Country }.Where(p => p.Length > 0));
}

/// <summary>
/// City search with Open-Meteo's Geocoding API (no key). The API matches Chinese names exactly and indexes some cities
/// under 臺 and some under 台, usually with 市 (臺中市, 台北市), so a Chinese query is asked in both spellings, with and
/// without 市. The answers are merged, largest place first; one spelling failing does not lose the others.
/// </summary>
public sealed class GeocodingClient(HttpClient http)
{
    private const int Limit = 5;

    public async Task<(PiStatus Status, IReadOnlyList<GeoPlace> Places)> SearchAsync(string name, string language, CancellationToken ct = default)
    {
        var answers = await Task.WhenAll(Spellings(name).Select(spelling => AskAsync(spelling, language, ct)));
        if (answers.All(a => a is null))
            return (PiStatus.Unreachable, []);
        return (PiStatus.Ok, [.. answers.SelectMany(a => a ?? [])
            .DistinctBy(r => r.Id)
            .OrderByDescending(r => r.Population)
            .Take(Limit)
            .Select(r => r.Place)]);
    }

    private static IEnumerable<string> Spellings(string name)
    {
        if (!name.Any(c => c is >= '\u4e00' and <= '\u9fff'))
            return [name];
        string[] bases = [name, name.Replace('台', '臺'), name.Replace('臺', '台')];
        var suffixed = "市縣县區区".Contains(name[^1]) ? [] : bases.Select(b => b + "市");
        return bases.Concat(suffixed).Distinct();
    }

    /// <summary>The matches for one spelling; null when the request failed.</summary>
    private async Task<IReadOnlyList<(long Id, long Population, GeoPlace Place)>?> AskAsync(string name, string language, CancellationToken ct)
    {
        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count={Limit}&language={language}&format=json";
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
                return null;
            // No match is an answer without a "results" key.
            var results = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!["results"]?.AsArray() ?? [];
            return [.. results.OfType<JsonObject>().Select(r => ((long?)r["id"] ?? 0, (long?)r["population"] ?? 0,
                new GeoPlace((string?)r["name"] ?? "", (string?)r["admin2"] ?? (string?)r["admin1"] ?? "", (string?)r["country"] ?? "",
                    (double?)r["latitude"] ?? 0, (double?)r["longitude"] ?? 0)))];
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidOperationException or FormatException
            || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }
}

public enum WeatherCondition { Clear, Partly, Cloudy, Rain, Storm, Snow, Fog }

public sealed record CurrentWeather(double Temp, double Feels, int Humidity, WeatherCondition Condition);

/// <summary>The weather right now from Open-Meteo's forecast API (no key).</summary>
public sealed class ForecastClient(HttpClient http)
{
    /// <returns>Null when there is no usable answer, whatever the reason.</returns>
    public async Task<CurrentWeather?> GetCurrentAsync(double lat, double lon, string units, CancellationToken ct = default)
    {
        var url = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code")
            + (units == "imperial" ? "&temperature_unit=fahrenheit" : "");
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
                return null;
            var now = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?["current"];
            return (double?)now?["temperature_2m"] is { } temp && (double?)now["apparent_temperature"] is { } feels
                && (double?)now["relative_humidity_2m"] is { } humidity && (double?)now["weather_code"] is { } code
                    ? new CurrentWeather(temp, feels, (int)Math.Round(humidity), FromWmo((int)code))
                    : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidOperationException or FormatException
            || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }

    public static WeatherCondition FromWmo(int code) => code switch
    {
        0 => WeatherCondition.Clear,
        1 or 2 => WeatherCondition.Partly,
        45 or 48 => WeatherCondition.Fog,
        (>= 51 and <= 67) or (>= 80 and <= 82) => WeatherCondition.Rain,
        (>= 71 and <= 77) or 85 or 86 => WeatherCondition.Snow,
        >= 95 and <= 99 => WeatherCondition.Storm,
        _ => WeatherCondition.Cloudy,
    };
}
