using System.Net;
using System.Text.Json;

namespace CatToolBox.Core.Apify;

/// <summary>The two Apify calls the tool needs.</summary>
public interface IApifyClient
{
    /// <summary>Dataset ids of the most recent successful runs, newest first.</summary>
    Task<IReadOnlyList<string>> GetDatasetIdsAsync(string token, ApifySourceKind kind, string sourceId, int limit, CancellationToken ct);

    Task<IReadOnlyList<JsonElement>> GetItemsAsync(string token, string datasetId, CancellationToken ct);
}

/// <summary>Apify answered with an error status.</summary>
public sealed class ApifyException(HttpStatusCode status, string? apiMessage) : Exception(apiMessage ?? $"HTTP {(int)status}")
{
    public HttpStatusCode Status { get; } = status;
    public string? ApiMessage { get; } = apiMessage;
}

public interface IApifySettingsStore
{
    ApifySettings Current { get; }

    /// <summary>The Apify API token, empty when not set. Stored encrypted.</summary>
    string Token { get; }

    void Update(ApifySettings settings);
    void SetToken(string token);
    event EventHandler? Changed;
}

/// <summary>Which posts were seen (de-duplication) and which ones matched. Safe to use from any thread.</summary>
public interface IPostStore
{
    bool IsEmpty { get; }

    /// <summary>A snapshot, newest first.</summary>
    IReadOnlyList<ApifyPost> Matches { get; }

    /// <summary>True the first time an id is marked.</summary>
    bool MarkSeen(string id);

    /// <summary>Adds at the top; the oldest entries are dropped past the limit.</summary>
    void AddMatch(ApifyPost post);

    void ClearMatches();
    void ClearSeen();
    void Save();
}
