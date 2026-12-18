using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CatToolBox.Core.Updates;

namespace CatToolBox.Infrastructure.Updates;

/// <summary>
/// The newest release of a GitHub repository (<c>/releases/latest</c>: the newest published one, never a draft or a pre-release).
/// Only the repository name and a generic client name are sent; no token, nothing about the user. The page address comes from the
/// answer, so it is used only when it is an https address on github.com; otherwise the repository's releases page is used.
/// </summary>
public sealed class GitHubReleaseSource(HttpClient http, string repository = GitHubReleaseSource.DefaultRepository) : IReleaseSource
{
    public const string DefaultRepository = "minexo79/CatToolbox";

    public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("CatToolBox");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;                       // nothing published yet
            if (!response.IsSuccessStatusCode)
                throw new ReleaseSourceException($"HTTP {(int)response.StatusCode}");
            var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct)) as JsonObject;
            if ((string?)json?["tag_name"] is not { Length: > 0 } tag)
                throw new ReleaseSourceException("no tag_name");
            return new ReleaseInfo(tag, SafePage((string?)json["html_url"]));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidCastException or InvalidOperationException
            || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new ReleaseSourceException(ex.GetType().Name, ex);
        }
    }

    private string SafePage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == "github.com"
            ? uri.AbsoluteUri
            : $"https://github.com/{repository}/releases/latest";
}
