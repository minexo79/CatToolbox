using CatToolBox.Core.Terminals;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>
/// Shared plumbing for transports: state, events, and a guarantee that nothing is raised after disposal.
/// </summary>
public abstract class TransportBase : ITransport
{
    private readonly object _gate = new();
    private volatile bool _disposed;
    private TransportState _state = TransportState.Disconnected;

    public TransportState State
    {
        get { lock (_gate) return _state; }
    }

    public event Action<ReadOnlyMemory<byte>>? DataReceived;

    public event Action<TransportStateChange>? StateChanged;

    protected bool IsDisposed => _disposed;

    public abstract Task ConnectAsync(CancellationToken ct);

    public abstract Task DisconnectAsync();

    public abstract Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct);

    /// <summary>Moves to a new state and tells listeners. Ignored after disposal; a repeat of the same state without an error is not raised twice.</summary>
    protected void SetState(TransportState state, string? errorKey = null)
    {
        if (_disposed) return;
        lock (_gate)
        {
            if (_state == state && errorKey is null) return;
            _state = state;
        }

        StateChanged?.Invoke(new TransportStateChange(state, errorKey));
    }

    protected void RaiseData(ReadOnlyMemory<byte> data)
    {
        if (!_disposed && !data.IsEmpty) DataReceived?.Invoke(data);
    }

    protected void EnsureConnected()
    {
        if (State != TransportState.Connected) throw new InvalidOperationException("The transport is not connected.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        try { await DisconnectAsync().ConfigureAwait(false); }
        catch { /* closing must never throw */ }
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}
