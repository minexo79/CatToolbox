namespace CatToolBox.Core.Meetings;

public enum LlmProvider { None, Gemini, Groq, OpenRouter, Ollama, OpenAi, Claude, Custom }

/// <param name="BaseUrl">Empty for <see cref="LlmProvider.Custom"/>: the user types it.</param>
/// <param name="IsLocal">The transcript stays on this computer.</param>
public sealed record LlmPreset(LlmProvider Provider, string BaseUrl, bool IsLocal, bool NeedsKey);

public static class LlmPresets
{
    public static IReadOnlyList<LlmPreset> All { get; } =
    [
        new(LlmProvider.Gemini, "https://generativelanguage.googleapis.com/v1beta/openai", false, true),
        new(LlmProvider.Groq, "https://api.groq.com/openai/v1", false, true),
        new(LlmProvider.OpenRouter, "https://openrouter.ai/api/v1", false, true),
        new(LlmProvider.Ollama, "http://localhost:11434/v1", true, false),
        new(LlmProvider.OpenAi, "https://api.openai.com/v1", false, true),
        new(LlmProvider.Claude, "https://api.anthropic.com/v1", false, true),
        new(LlmProvider.Custom, "", false, false),
    ];

    public static LlmPreset Get(LlmProvider provider) => All.Single(p => p.Provider == provider);
}

/// <summary>The meeting-notes settings in settings.json. API keys are stored encrypted on their own.</summary>
public sealed record MeetingSettings
{
    public LlmProvider Provider { get; init; } = LlmProvider.None;

    /// <summary>Base address for <see cref="LlmProvider.Custom"/>.</summary>
    public string CustomBaseUrl { get; init; } = "";

    /// <summary>The model picked for each provider.</summary>
    public IReadOnlyDictionary<LlmProvider, string> Models { get; init; } = new Dictionary<LlmProvider, string>();

    public int IntervalMinutes { get; init; } = 3;

    public MeetingSettings Normalize() => this with
    {
        Provider = Enum.IsDefined(Provider) ? Provider : LlmProvider.None,
        CustomBaseUrl = CustomBaseUrl ?? "",
        Models = Models ?? new Dictionary<LlmProvider, string>(),
        IntervalMinutes = Math.Clamp(IntervalMinutes, 1, 30),
    };
}
