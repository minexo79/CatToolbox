using System.Net.Http.Headers;
using System.Text.Json;
using CatToolBox.Core.Apify;

namespace CatToolBox.Infrastructure.Apify;

/// <summary>
/// The two Apify endpoints: list the recent runs of a Task / Actor, and read a run's dataset.
/// <paramref name="http"/> must have the API base address set.
/// </summary>
public sealed class ApifyClient(HttpClient http) : IApifyClient
{
    public async Task<IReadOnlyList<string>> GetDatasetIdsAsync(
        string token, ApifySourceKind kind, string sourceId, int limit, CancellationToken ct)
    {
        var prefix = kind == ApifySourceKind.Task ? "actor-tasks" : "acts";
        var root = await GetJsonAsync(token,
            $"{prefix}/{Uri.EscapeDataString(sourceId.Trim())}/runs?desc=1&limit={limit}&status=SUCCEEDED", ct);

        if (!TryObject(root, "data", out var data) || !data.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return [];

        return [.. items.EnumerateArray()
            .Where(run => Text(run, "status") == "SUCCEEDED")
            .Select(run => Text(run, "defaultDatasetId"))
            .Where(id => !string.IsNullOrEmpty(id))
            .Select(id => id!)];
    }

    public async Task<IReadOnlyList<JsonElement>> GetItemsAsync(string token, string datasetId, CancellationToken ct)
    {
        var root = await GetJsonAsync(token, $"datasets/{Uri.EscapeDataString(datasetId)}/items?clean=true&format=json", ct);
        return root.ValueKind == JsonValueKind.Array ? [.. root.EnumerateArray()] : [];
    }

    private async Task<JsonElement> GetJsonAsync(string token, string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new ApifyException(response.StatusCode, ErrorMessage(body));
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private static string? ErrorMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return TryObject(document.RootElement, "error", out var error) ? Text(error, "message") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryObject(JsonElement element, string name, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Object;
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
}
