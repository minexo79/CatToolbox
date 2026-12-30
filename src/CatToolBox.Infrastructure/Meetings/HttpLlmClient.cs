using System.Net.Http.Json;
using System.Text.Json;
using CatToolBox.Core.Meetings;

namespace CatToolBox.Infrastructure.Meetings;

/// <summary>What the two wire formats share: send, turn every failure into an <see cref="LlmException"/>, list models.</summary>
internal abstract class HttpLlmClient(HttpClient http, string baseUrl) : ILlmClient
{
    public abstract Task<string> CompleteAsync(string system, string user, CancellationToken ct);

    protected virtual string ModelsPath => "models";

    protected abstract void Authorize(HttpRequestMessage request);

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct)
    {
        var reply = await SendAsync(HttpMethod.Get, ModelsPath, null, ct);
        return Read(() => reply.GetProperty("data").EnumerateArray()
            .Select(m => m.GetProperty("id").GetString()!).Order(StringComparer.Ordinal).ToList());
    }

    protected async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, $"{baseUrl.TrimEnd('/')}/{path}");
            if (body is not null)
                request.Content = JsonContent.Create(body);
            Authorize(request);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new LlmException($"HTTP {(int)response.StatusCode}", response.Headers.RetryAfter?.Delta);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return document.RootElement.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new LlmException("timeout");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or UriFormatException or InvalidOperationException or NotSupportedException or FormatException)
        {
            throw new LlmException(ex.GetType().Name);
        }
    }

    /// <summary>Reads a reply of an unexpected shape as a failed call.</summary>
    protected static T Read<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or ArgumentException)
        {
            throw new LlmException("unexpected reply");
        }
    }

    protected static string NotBlank(string? text) =>
        string.IsNullOrWhiteSpace(text) ? throw new LlmException("empty reply") : text;
}

/// <summary>Gemini, Groq, OpenRouter, Ollama, OpenAI and custom addresses.</summary>
internal sealed class OpenAiCompatibleClient(HttpClient http, string baseUrl, string key, string model) : HttpLlmClient(http, baseUrl)
{
    protected override void Authorize(HttpRequestMessage request)
    {
        if (key.Length > 0)
            request.Headers.Authorization = new("Bearer", key);
    }

    public override async Task<string> CompleteAsync(string system, string user, CancellationToken ct)
    {
        var reply = await SendAsync(HttpMethod.Post, "chat/completions", new
        {
            model,
            messages = new[] { new { role = "system", content = system }, new { role = "user", content = user } },
        }, ct);
        return NotBlank(Read(() => reply.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()));
    }
}

/// <summary>Claude's own Messages API.</summary>
internal sealed class AnthropicClient(HttpClient http, string baseUrl, string key, string model) : HttpLlmClient(http, baseUrl)
{
    // Room for the thinking some models always do as well as the minutes themselves.
    private const int MaxTokens = 16000;

    protected override string ModelsPath => "models?limit=1000";

    protected override void Authorize(HttpRequestMessage request)
    {
        request.Headers.Add("x-api-key", key);
        request.Headers.Add("anthropic-version", "2023-06-01");
    }

    public override async Task<string> CompleteAsync(string system, string user, CancellationToken ct)
    {
        var reply = await SendAsync(HttpMethod.Post, "messages",
            new { model, max_tokens = MaxTokens, system, messages = new[] { new { role = "user", content = user } } }, ct);
        var stop = Read(() => reply.TryGetProperty("stop_reason", out var reason) ? reason.GetString() : null);
        if (stop is "refusal" or "max_tokens")
            throw new LlmException($"stopped: {stop}");
        return NotBlank(Read(() => string.Concat(reply.GetProperty("content").EnumerateArray()
            .Where(block => block.GetProperty("type").GetString() == "text")
            .Select(block => block.GetProperty("text").GetString()))));
    }
}
