using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

/// <summary>A transport that does what the test tells it to.</summary>
public sealed class FakeTransport : ITransport
{
    public TransportState State { get; private set; } = TransportState.Disconnected;
    public List<byte[]> Sent { get; } = [];
    public bool Disposed { get; private set; }
    public bool FailConnect { get; set; }
    public List<(int Columns, int Rows)> Resized { get; } = [];

    public Task ResizeAsync(int columns, int rows)
    {
        Resized.Add((columns, rows));
        return Task.CompletedTask;
    }

    public event Action<ReadOnlyMemory<byte>>? DataReceived;
    public event Action<TransportStateChange>? StateChanged;

    public Task ConnectAsync(CancellationToken ct)
    {
        Raise(TransportState.Connecting, null);
        if (FailConnect) Raise(TransportState.Failed, "Terminal.Error.ConnectFailed");
        else Raise(TransportState.Connected, null);
        return Task.CompletedTask;
    }

    public Task DisconnectAsync()
    {
        Raise(TransportState.Disconnected, null);
        return Task.CompletedTask;
    }

    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (State != TransportState.Connected) throw new InvalidOperationException("not connected");
        Sent.Add(data.ToArray());
        return Task.CompletedTask;
    }

    public void Raise(byte[] data) => DataReceived?.Invoke(data);

    public void Raise(TransportState state, string? errorKey)
    {
        State = state;
        StateChanged?.Invoke(new TransportStateChange(state, errorKey));
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Hands out the prepared fakes and remembers what it was asked to create.</summary>
public sealed class FakeTransportFactory : ITransportFactory
{
    private readonly Queue<FakeTransport> _queue = new();

    public List<(TransportOptions Options, SshCredentials? Credentials)> Requests { get; } = [];
    public List<FakeTransport> Created { get; } = [];
    public FakeTransport Last => Created[^1];

    public FakeTransportFactory Prepare(FakeTransport transport)
    {
        _queue.Enqueue(transport);
        return this;
    }

    public ITransport Create(TransportOptions options, SshCredentials? credentials)
    {
        Requests.Add((options, credentials));
        var t = _queue.Count > 0 ? _queue.Dequeue() : new FakeTransport();
        Created.Add(t);
        return t;
    }
}
