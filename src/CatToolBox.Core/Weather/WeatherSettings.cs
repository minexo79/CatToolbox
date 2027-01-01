namespace CatToolBox.Core.Weather;

/// <summary>
/// Where the weather is looked up and how. The app owns these; a RiserBot gets a copy, so what could not be sent yet is
/// remembered in <see cref="PendingKeys"/>.
/// </summary>
public sealed record WeatherSettings
{
    public string City { get; init; } = "";
    public double Lat { get; init; }
    public double Lon { get; init; }
    public string Units { get; init; } = "metric";
    public int IntervalMinutes { get; init; } = 15;

    /// <summary>The <c>weather.*</c> keys changed here that the Pi has not accepted yet.</summary>
    public IReadOnlyList<string> PendingKeys { get; init; } = [];

    /// <summary>What the Pi already had was taken over (done once).</summary>
    public bool Imported { get; init; }

    /// <summary>The weather is looked up by the coordinates; a city name alone is only a label.</summary>
    public bool HasPlace => Lat != 0 || Lon != 0;

    public WeatherSettings Normalize() => this with
    {
        City = City ?? "",
        Lat = double.IsFinite(Lat) ? Math.Clamp(Lat, -90, 90) : 0,
        Lon = double.IsFinite(Lon) ? Math.Clamp(Lon, -180, 180) : 0,
        Units = Units == "imperial" ? "imperial" : "metric",
        IntervalMinutes = IntervalMinutes is 5 or 15 or 30 or 60 ? IntervalMinutes : 15,
        PendingKeys = PendingKeys ?? [],
    };
}
