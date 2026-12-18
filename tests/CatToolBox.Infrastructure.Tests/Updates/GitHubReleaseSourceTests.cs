using System.Net;
using System.Text;
using CatToolBox.Core.Updates;
using CatToolBox.Infrastructure.Updates;

namespace CatToolBox.Infrastructure.Tests.Updates;

public sealed class GitHubReleaseSourceTests
{
    private sealed class Handler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(respond());
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static (GitHubReleaseSource Source, Handler Handler) Create(Func<HttpResponseMessage> respond)
    {
        var handler = new Handler(respond);
        return (new GitHubReleaseSource(new HttpClient(handler)), handler);
    }

    [Fact]
    public async Task It_reads_the_tag_and_the_release_page()
    {
        var (source, handler) = Create(() => Json("""{"tag_name":"v0.3.2","html_url":"https://github.com/minexo79/CatToolbox/releases/tag/v0.3.2","draft":false}"""));
        var release = await source.GetLatestAsync(default);
        Assert.Equal(new ReleaseInfo("v0.3.2", "https://github.com/minexo79/CatToolbox/releases/tag/v0.3.2"), release);
        var request = handler.Requests.Single();
        Assert.Equal("https://api.github.com/repos/minexo79/CatToolbox/releases/latest", request.RequestUri!.AbsoluteUri);
        Assert.Equal("CatToolBox", request.Headers.UserAgent.ToString());
        Assert.Null(request.Headers.Authorization);
    }

    [Fact]
    public async Task No_release_published_yet_is_null()
    {
        var (source, _) = Create(() => Json("{}", HttpStatusCode.NotFound));
        Assert.Null(await source.GetLatestAsync(default));
    }

    [Theory]
    [InlineData("http://github.com/x/y/releases/tag/v1")]          // not https
    [InlineData("https://evil.example/releases/tag/v1")]           // not github.com
    [InlineData("file:///C:/Windows/notepad.exe")]
    [InlineData("")]
    public async Task A_page_address_that_is_not_https_github_falls_back_to_the_releases_page(string url)
    {
        var (source, _) = Create(() => Json($$"""{"tag_name":"v0.3.2","html_url":"{{url}}"}"""));
        var release = await source.GetLatestAsync(default);
        Assert.Equal("https://github.com/minexo79/CatToolbox/releases/latest", release!.Url);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]       // rate limited
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task An_error_status_is_a_ReleaseSourceException(HttpStatusCode code)
    {
        var (source, _) = Create(() => Json("{}", code));
        await Assert.ThrowsAsync<ReleaseSourceException>(() => source.GetLatestAsync(default));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"tag_name":""}""")]
    [InlineData("""{"tag_name":5}""")]
    [InlineData("{}")]
    public async Task An_answer_that_is_not_a_release_is_a_ReleaseSourceException(string body)
    {
        var (source, _) = Create(() => Json(body));
        await Assert.ThrowsAsync<ReleaseSourceException>(() => source.GetLatestAsync(default));
    }

    [Fact]
    public async Task A_network_failure_is_a_ReleaseSourceException()
    {
        var (source, _) = Create(() => throw new HttpRequestException("offline"));
        await Assert.ThrowsAsync<ReleaseSourceException>(() => source.GetLatestAsync(default));
    }
}
