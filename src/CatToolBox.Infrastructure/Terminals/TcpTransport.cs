using System.Net.Sockets;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>TCP client. The peer closing the connection is a normal Disconnected, not a failure.</summary>
public sealed class TcpTransport : TransportBase
{
    private readonly TcpOptions _options;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _cts;

    public TcpTransport(TcpOptions options) => _options = options;

    public override async Task ConnectAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.Host) || _options.Port is < 1 or > 65_535)
        {
            SetState(TransportState.Failed, "Terminal.Error.InvalidAddress");
            return;
        }

        await DisconnectAsync().ConfigureAwait(false);
        SetState(TransportState.Connecting);

        var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, _options.ConnectTimeoutSeconds)));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await client.ConnectAsync(_options.Host.Trim(), _options.Port, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            client.Dispose();
            if (timeout.IsCancellationRequested && !ct.IsCancellationRequested) SetState(TransportState.Failed, "Terminal.Error.Timeout");
            else SetState(TransportState.Disconnected);
            return;
        }
        catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException)
        {
            client.Dispose();
            SetState(TransportState.Failed, "Terminal.Error.ConnectFailed");
            return;
        }

        _client = client;
        _stream = client.GetStream();
        _cts = new CancellationTokenSource();
        SetState(TransportState.Connected);
        _ = Task.Run(() => ReceiveLoopAsync(_stream, _cts.Token));
    }

    private async Task ReceiveLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
                if (n == 0) break;
                RaiseData(buffer.AsMemory(0, n).ToArray());
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException or InvalidOperationException) { }

        if (ct.IsCancellationRequested) return;
        Release();
        SetState(TransportState.Disconnected, "Terminal.Error.Closed");
    }

    public override async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        EnsureConnected();
        var stream = _stream ?? throw new InvalidOperationException("The transport is not connected.");
        try
        {
            await stream.WriteAsync(data, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException)
        {
            Release();
            SetState(TransportState.Disconnected, "Terminal.Error.Closed");
        }
    }

    public override Task DisconnectAsync()
    {
        Release();
        SetState(TransportState.Disconnected);
        return Task.CompletedTask;
    }

    private void Release()
    {
        var cts = Interlocked.Exchange(ref _cts, null);
        var client = Interlocked.Exchange(ref _client, null);
        _stream = null;
        try { cts?.Cancel(); } catch (ObjectDisposedException) { }
        client?.Dispose();
        cts?.Dispose();
    }
}
