using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;

namespace CatToolBox.Infrastructure.Meetings;

public sealed class LlmClientFactory(HttpClient http, ISecretStore secrets) : ILlmClientFactory
{
    /// <summary>The secret name of a service's API key.</summary>
    public static string KeyName(LlmProvider provider) => "llm-" + provider.ToString().ToLowerInvariant();

    public ILlmClient? Create(MeetingSettings settings) =>
        settings.Models.TryGetValue(settings.Provider, out var model) && !string.IsNullOrWhiteSpace(model)
            ? Build(settings, model.Trim())
            : null;

    public ILlmClient? CreateForListing(MeetingSettings settings) => Build(settings, "");

    private ILlmClient? Build(MeetingSettings settings, string model)
    {
        if (settings.Provider == LlmProvider.None)
            return null;
        var baseUrl = settings.Provider == LlmProvider.Custom
            ? settings.CustomBaseUrl.Trim()
            : LlmPresets.Get(settings.Provider).BaseUrl;
        if (baseUrl.Length == 0)
            return null;
        var key = secrets.Get(KeyName(settings.Provider));
        return settings.Provider == LlmProvider.Claude
            ? new AnthropicClient(http, baseUrl, key, model)
            : new OpenAiCompatibleClient(http, baseUrl, key, model);
    }
}
