using System.Net;
using System.Text.Json;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure.Meetings;
using NSubstitute;

namespace CatToolBox.Infrastructure.Tests.Meetings;

public sealed class LlmClientTests
{
    private sealed class Fake(HttpStatusCode status, string body, string? retryAfter = null) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
            if (retryAfter is not null)
                response.Headers.Add("Retry-After", retryAfter);
            return response;
        }
    }

    private const string ChatReply = """{"choices":[{"message":{"content":"minutes"}}]}""";

    private static ILlmClient Client(Fake handler, LlmProvider provider, string key = "sk-secret", string model = "m1", string custom = "")
    {
        var secrets = Substitute.For<ISecretStore>();
        secrets.Get(Arg.Any<string>()).Returns("");
        secrets.Get("llm-" + provider.ToString().ToLowerInvariant()).Returns(key);
        var settings = new MeetingSettings
        {
            Provider = provider, CustomBaseUrl = custom,
            Models = new Dictionary<LlmProvider, string> { [provider] = model },
        };
        return new LlmClientFactory(new HttpClient(handler), secrets).Create(settings)!;
    }

    private static JsonElement Json(string body) => JsonDocument.Parse(body).RootElement;

    [Theory]
    [InlineData("""{"error":{"message":"Rate limit exceeded: free-models-per-day","code":429}}""", "HTTP 429: Rate limit exceeded: free-models-per-day")]
    [InlineData("""{"error":{"message":"Provider returned error","metadata":{"raw":"busy upstream"}}}""", "HTTP 429: Provider returned error (busy upstream)")]
    [InlineData("""[{"error":{"message":"quota"}}]""", "HTTP 429: quota")]
    [InlineData("""{"error":"model not found"}""", "HTTP 429: model not found")]
    [InlineData("<html>gateway</html>", "HTTP 429")]
    [InlineData("""{"error":{"message":"bad key sk-secret\nretry"}}""", "HTTP 429: bad key *** retry")]
    public async Task A_refused_call_says_what_the_service_said(string body, string expected)
    {
        var client = Client(new Fake(HttpStatusCode.TooManyRequests, body), LlmProvider.OpenRouter);

        var error = await Assert.ThrowsAsync<LlmException>(() => client.CompleteAsync("s", "u", default));

        Assert.Equal(expected, error.Message);
    }

    [Fact]
    public async Task A_long_explanation_is_cut_short()
    {
        var client = Client(new Fake(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"" + new string('x', 900) + "\"}}"), LlmProvider.Groq);

        var error = await Assert.ThrowsAsync<LlmException>(() => client.CompleteAsync("s", "u", default));

        Assert.Equal("HTTP 400: " + new string('x', 300) + "…", error.Message);
    }

    [Fact]
    public async Task OpenAi_sends_model_and_bearer_and_reads_the_reply()
    {
        var fake = new Fake(HttpStatusCode.OK, ChatReply);

        Assert.Equal("minutes", await Client(fake, LlmProvider.Groq).CompleteAsync("sys", "usr", default));

        var (request, body) = Assert.Single(fake.Sent);
        Assert.Equal("https://api.groq.com/openai/v1/chat/completions", request.RequestUri!.ToString());
        Assert.Equal("Bearer sk-secret", request.Headers.Authorization!.ToString());
        Assert.Equal("m1", Json(body).GetProperty("model").GetString());
        Assert.Equal("system", Json(body).GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Equal("usr", Json(body).GetProperty("messages")[1].GetProperty("content").GetString());
        Assert.False(Json(body).TryGetProperty("temperature", out _));
    }

    [Fact]
    public async Task Ollama_sends_no_authorization_header()
    {
        var fake = new Fake(HttpStatusCode.OK, ChatReply);

        await Client(fake, LlmProvider.Ollama, key: "").CompleteAsync("s", "u", default);

        Assert.Null(fake.Sent[0].Request.Headers.Authorization);
    }

    [Fact]
    public async Task Custom_address_may_end_with_a_slash()
    {
        var fake = new Fake(HttpStatusCode.OK, ChatReply);

        await Client(fake, LlmProvider.Custom, custom: "http://box:8000/v1/").CompleteAsync("s", "u", default);

        Assert.Equal("http://box:8000/v1/chat/completions", fake.Sent[0].Request.RequestUri!.ToString());
    }

    [Fact]
    public async Task Claude_sends_version_and_key_and_skips_thinking_blocks()
    {
        var fake = new Fake(HttpStatusCode.OK,
            """{"stop_reason":"end_turn","content":[{"type":"thinking","thinking":""},{"type":"text","text":"a"},{"type":"text","text":"b"}]}""");

        Assert.Equal("ab", await Client(fake, LlmProvider.Claude).CompleteAsync("sys", "usr", default));

        var (request, body) = Assert.Single(fake.Sent);
        Assert.Equal("https://api.anthropic.com/v1/messages", request.RequestUri!.ToString());
        Assert.Equal("sk-secret", request.Headers.GetValues("x-api-key").Single());
        Assert.Equal("2023-06-01", request.Headers.GetValues("anthropic-version").Single());
        Assert.Equal(16000, Json(body).GetProperty("max_tokens").GetInt32());
        Assert.Equal("sys", Json(body).GetProperty("system").GetString());
        Assert.Equal("user", Json(body).GetProperty("messages")[0].GetProperty("role").GetString());
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("max_tokens")]
    public async Task Claude_refusal_and_max_tokens_are_errors(string reason)
    {
        var fake = new Fake(HttpStatusCode.OK, $$"""{"stop_reason":"{{reason}}","content":[{"type":"text","text":"half"}]}""");

        await Assert.ThrowsAsync<LlmException>(() => Client(fake, LlmProvider.Claude).CompleteAsync("s", "u", default));
    }

    [Theory]
    [InlineData("""{"choices":[]}""")]
    [InlineData("""{"choices":[{"message":{"content":"  "}}]}""")]
    [InlineData("<html>")]
    public async Task Unreadable_or_blank_replies_are_errors(string body) =>
        await Assert.ThrowsAsync<LlmException>(() =>
            Client(new Fake(HttpStatusCode.OK, body), LlmProvider.OpenAi).CompleteAsync("s", "u", default));

    [Fact]
    public async Task Status_429_carries_retry_after()
    {
        var error = await Assert.ThrowsAsync<LlmException>(() =>
            Client(new Fake(HttpStatusCode.TooManyRequests, "{}", "30"), LlmProvider.Groq).CompleteAsync("s", "u", default));

        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryAfter);
    }

    [Fact]
    public async Task Error_messages_never_contain_key_or_body()
    {
        var error = await Assert.ThrowsAsync<LlmException>(() => Client(
            new Fake(HttpStatusCode.Unauthorized, "sk-secret transcript"), LlmProvider.OpenAi).CompleteAsync("s", "u", default));

        Assert.Contains("401", error.Message);
        Assert.DoesNotContain("sk-secret", error.ToString());
        Assert.DoesNotContain("transcript", error.ToString());
    }

    [Fact]
    public async Task A_bad_address_is_an_llm_error() =>
        await Assert.ThrowsAsync<LlmException>(() => Client(
            new Fake(HttpStatusCode.OK, ChatReply), LlmProvider.Custom, custom: "not a url").CompleteAsync("s", "u", default));

    [Theory]
    [InlineData(LlmProvider.Gemini, "https://generativelanguage.googleapis.com/v1beta/openai/models")]
    [InlineData(LlmProvider.Claude, "https://api.anthropic.com/v1/models?limit=1000")]
    public async Task ListModels_reads_data_ids(LlmProvider provider, string url)
    {
        var fake = new Fake(HttpStatusCode.OK, """{"data":[{"id":"b"},{"id":"a"}]}""");

        Assert.Equal(["a", "b"], await Client(fake, provider).ListModelsAsync(default));
        Assert.Equal(url, fake.Sent[0].Request.RequestUri!.ToString());
    }

    [Fact]
    public void Nothing_to_talk_to_gives_no_client()
    {
        var factory = new LlmClientFactory(new HttpClient(), Substitute.For<ISecretStore>());

        Assert.Null(factory.Create(new MeetingSettings()));
        Assert.Null(factory.Create(new MeetingSettings { Provider = LlmProvider.Groq }));   // no model picked
        Assert.Null(factory.CreateForListing(new MeetingSettings()));
        Assert.Null(factory.CreateForListing(new MeetingSettings { Provider = LlmProvider.Custom }));
        Assert.NotNull(factory.CreateForListing(new MeetingSettings { Provider = LlmProvider.Groq }));
    }
}
