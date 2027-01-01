namespace CatToolBox.Core.Meetings;

public interface ILlmClient
{
    Task<string> CompleteAsync(string system, string user, CancellationToken ct);
    Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct);
}

/// <summary>A failed call. The message names the status or reason only, never the request or the reply.</summary>
public sealed class LlmException(string message, TimeSpan? retryAfter = null) : Exception(message)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

public interface ILlmClientFactory
{
    /// <summary>Null when no service or no model is chosen.</summary>
    ILlmClient? Create(MeetingSettings settings);

    /// <summary>A client that can only be asked for its models; null when there is no address to ask.</summary>
    ILlmClient? CreateForListing(MeetingSettings settings);
}
