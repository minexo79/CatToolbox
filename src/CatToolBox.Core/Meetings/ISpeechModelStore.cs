namespace CatToolBox.Core.Meetings;

public enum ModelState { Missing, Downloading, Ready }

/// <summary>The speech recognition model on disk. It is downloaded when the user asks, not shipped with the app.</summary>
public interface ISpeechModelStore
{
    ModelState State { get; }

    /// <summary>0..1, of the current or last download.</summary>
    double Progress { get; }

    string Directory { get; }
    long DownloadBytes { get; }

    /// <summary>State or progress changed; may come from a background thread.</summary>
    event EventHandler? Changed;

    /// <summary>Calls made while a download runs share it.</summary>
    Task DownloadAsync(CancellationToken ct = default);

    void Cancel();
    void Delete();
}

public sealed record ModelPackage(string Name, Uri Url, long Bytes, string Sha256, IReadOnlyList<string> Files);
