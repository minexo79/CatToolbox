namespace CatToolBox.Core.Terminals;

/// <summary>The ways a terminal page can reach a device.</summary>
public enum TransportKind { Serial, Tcp, Udp, Ssh }

/// <summary>Where a transport is in its life. Errors are reported with a key, never a localized string.</summary>
public enum TransportState { Disconnected, Connecting, Connected, Failed }

/// <summary>A state change; <see cref="ErrorKey"/> is a <c>Terminal.Error.*</c> key when the change is a failure or an unexpected close.</summary>
public sealed record TransportStateChange(TransportState State, string? ErrorKey);

/// <summary>
/// Moves bytes to and from a device. It knows nothing about encodings or line endings.
/// Events are raised on a background thread; the caller marshals them to the UI.
/// Failures never throw out of <see cref="ConnectAsync"/>; they surface as <see cref="StateChanged"/>.
/// </summary>
public interface ITransport : IAsyncDisposable
{
    TransportState State { get; }

    Task ConnectAsync(CancellationToken ct);

    Task DisconnectAsync();

    /// <exception cref="InvalidOperationException">The transport is not connected.</exception>
    Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct);

    /// <summary>Tells the far end the screen is now this many columns and rows (only SSH has a window size; other links ignore it).</summary>
    Task ResizeAsync(int columns, int rows) => Task.CompletedTask;

    event Action<ReadOnlyMemory<byte>>? DataReceived;

    event Action<TransportStateChange>? StateChanged;
}
