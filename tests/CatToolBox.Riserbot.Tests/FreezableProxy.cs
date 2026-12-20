using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CatToolBox.Riserbot.Tests;

/// <summary>
/// A TCP relay that can go silent without closing anything, like a Pi whose power was pulled. Clients must use
/// 127.0.0.1:Port; the Host header of the upgrade request is rewritten to localhost:target, the only one HttpListener serves.
/// </summary>
internal sealed class FreezableProxy : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly int _targetPort;
    public volatile bool Frozen;

    public FreezableProxy(int targetPort)
    {
        _targetPort = targetPort;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                var server = new TcpClient();
                await server.ConnectAsync(IPAddress.Loopback, _targetPort, _stop.Token);
                _ = Pipe(client, server, rewriteHost: true);
                _ = Pipe(server, client, rewriteHost: false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { }
    }

    private async Task Pipe(TcpClient from, TcpClient to, bool rewriteHost)
    {
        var buf = new byte[8192];
        var request = new StringBuilder();   // the upgrade request, until its blank line
        try
        {
            var a = from.GetStream();
            var b = to.GetStream();
            while (true)
            {
                var n = await a.ReadAsync(buf, _stop.Token);
                if (n == 0) break;
                var data = buf.AsMemory(0, n);
                if (rewriteHost)
                {
                    request.Append(Encoding.ASCII.GetString(buf, 0, n));
                    if (!request.ToString().Contains("\r\n\r\n"))
                        continue;   // the headers are not complete yet
                    data = Encoding.ASCII.GetBytes(request.ToString().Replace($"127.0.0.1:{Port}", $"localhost:{_targetPort}"));
                    rewriteHost = false;
                }
                if (!Frozen)
                    await b.WriteAsync(data, _stop.Token);
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or SocketException) { }
        finally
        {
            from.Dispose();
            to.Dispose();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
