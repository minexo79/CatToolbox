using System.Net;
using CatToolBox.Core.Apify;
using CatToolBox.Infrastructure.Apify;

namespace CatToolBox.Infrastructure.Tests.Apify;

public sealed class ApifyClientTests
{
    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private static (ApifyClient Client, FakeHandler Handler) Create(string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new FakeHandler(status, body);
        return (new ApifyClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.apify.com/v2/") }), handler);
    }

    [Theory]
    [InlineData(ApifySourceKind.Task, "actor-tasks")]
    [InlineData(ApifySourceKind.Actor, "acts")]
    public async Task Apify_client_sends_bearer_and_filters_runs(ApifySourceKind kind, string prefix)
    {
        var (sut, handler) = Create("""
            {"data":{"items":[{"status":"SUCCEEDED","defaultDatasetId":"d1"},{"status":"FAILED","defaultDatasetId":"d2"},
              {"status":"SUCCEEDED"},{"status":"SUCCEEDED","defaultDatasetId":"d3"}]}}
            """);

        var ids = await sut.GetDatasetIdsAsync("tok", kind, "me~job", 3, CancellationToken.None);

        Assert.Equal(["d1", "d3"], ids);
        var request = Assert.Single(handler.Requests);
        Assert.Equal($"https://api.apify.com/v2/{prefix}/me~job/runs?desc=1&limit=3&status=SUCCEEDED", request.RequestUri!.AbsoluteUri);
        Assert.Equal("Bearer tok", request.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task Apify_client_reads_dataset_items()
    {
        var (sut, handler) = Create("""[{"id":"1"},{"id":"2"}]""");

        var items = await sut.GetItemsAsync("tok", "d1", CancellationToken.None);

        Assert.Equal(2, items.Count);
        Assert.Equal("1", items[0].GetProperty("id").GetString());
        Assert.Equal("https://api.apify.com/v2/datasets/d1/items?clean=true&format=json", handler.Requests[0].RequestUri!.AbsoluteUri);
    }

    [Theory]
    [InlineData("""{"error":{"message":"bad token"}}""", "bad token")]
    [InlineData("<html>", null)]
    public async Task Apify_client_error_status_throws_with_the_api_message(string body, string? message)
    {
        var (sut, _) = Create(body, HttpStatusCode.Unauthorized);

        var error = await Assert.ThrowsAsync<ApifyException>(() => sut.GetItemsAsync("tok", "d1", CancellationToken.None));

        Assert.Equal(HttpStatusCode.Unauthorized, error.Status);
        Assert.Equal(message, error.ApiMessage);
    }
}
