using System.Text.Json;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Diagnostics;

/// <summary>Stands in for Apify during smoke runs, so no request leaves the machine: always the same one matching post.</summary>
public sealed class FakeApifyClient : IApifyClient
{
    public const string Caption = "SMOKECAPTION volunteers wanted for our photo day";

    public Task<IReadOnlyList<string>> GetDatasetIdsAsync(
        string token, ApifySourceKind kind, string sourceId, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(["smoke-dataset"]);

    public Task<IReadOnlyList<JsonElement>> GetItemsAsync(string token, string datasetId, CancellationToken ct)
    {
        using var item = JsonDocument.Parse(
            $$"""{"shortCode":"smoke1","ownerUsername":"smoke_club","caption":"{{Caption}}"}""");
        return Task.FromResult<IReadOnlyList<JsonElement>>([item.RootElement.Clone()]);
    }
}
