using System.Net;
using System.Net.Sockets;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>UDP: "connecting" binds the local port; datagrams go to the remote address when one is set.</summary>
public sealed class UdpTransport : TransportBase
{
    private readonly UdpOptions _options;
    private UdpClient? _client;
    private CancellationTokenSource? _cts;

    public UdpTransport(UdpOptions options) => _options = options;

    public override async Task ConnectAsync(CancellationToken ct)
    {
        if (_options.LocalPort is < 0 or > 65_535)
        {
            SetState(TransportState.Failed, "Terminal.Error.InvalidAddress");
            return;
        }

        await DisconnectAsync().ConfigureAwait(false);
        SetState(TransportState.Connecting);

        UdpClient client;
        try
        {
            client = new UdpClient(new IPEndPoint(IPAddress.Any, _options.LocalPort));
        }
        catch (SocketException e)
        {
            SetState(TransportState.Failed, e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied
                ? "Terminal.Error.PortInUse"
                : "Terminal.Error.ConnectFailed");
            return;
        }

        _client = client;
        _cts = new CancellationTokenSource();
        SetState(TransportState.Connected);
        _ = Task.Run(() => ReceiveLoopAsync(client, _cts.Token));
    }

    private async Task ReceiveLoopAsync(UdpClient client, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await client.ReceiveAsync(ct).ConfigureAwait(false);
                RaiseData(result.Buffer); // empty datagrams are skipped by RaiseData; the loop goes on
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset)
            {
                // Windows reports an earlier ICMP "port unreachable" on the next receive; it is not a failure.
            }
            catch (SocketException)
            {
                if (!ct.IsCancellationRequested)
                {
                    Release();
                    SetState(TransportState.Failed, "Terminal.Error.ConnectFailed");
                }

                return;
            }
        }
    }

    public override async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        EnsureConnected();
        var client = _client ?? throw new InvalidOperationException("The transport is not connected.");
        if (string.IsNullOrWhiteSpace(_options.RemoteHost) || _options.RemotePort is < 1 or > 65_535)
            throw new InvalidOperationException("No remote address is set.");

        try
        {
            await client.SendAsync(data, _options.RemoteHost.Trim(), _options.RemotePort, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            SetState(TransportState.Connected, "Terminal.Error.InvalidAddress");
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
        try { cts?.Cancel(); } catch (ObjectDisposedException) { }
        client?.Dispose();
        cts?.Dispose();
    }
}
