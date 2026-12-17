using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace CatToolBox.Riserbot.Tests;

/// <summary>A riserbotd stand-in on localhost: records what the agent sends and answers the handshake as told.</summary>
internal sealed class FakeRiserbotd : IDisposable
{
    private readonly HttpListener _http = new();
    private readonly CancellationTokenSource _stop = new();
    private WebSocket? _current;

    public FakeRiserbotd()
    {
        int port;
        using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        _http.Prefixes.Add($"http://localhost:{port}/");
        _http.Start();
        Uri = new Uri($"ws://localhost:{port}/ws/agent");
        _ = AcceptLoop();
    }

    public Uri Uri { get; }
    public string? ReplyToHello { get; set; } = """{"type":"hello.ack","proto":1}""";
    /// <summary>Close the connection (TCP included) right after replying to hello.</summary>
    public bool DropAfterHello { get; set; }
    /// <summary>After replying to hello, stop reading: pings go unanswered, like a Pi that lost power without closing.</summary>
    public bool SilentAfterHello { get; set; }
    public int Connections;
    public List<JsonObject> Received { get; } = [];
    private readonly List<string> _texts = [];
    private readonly object _gate = new();

    /// <summary>The messages as they came over the socket, before parsing.</summary>
    public IReadOnlyList<string> Texts { get { lock (_gate) return [.. _texts]; } }

    public IReadOnlyList<JsonObject> Messages { get { lock (_gate) return [.. Received]; } }

    public async Task SendAsync(string text)
    {
        var ws = _current ?? throw new InvalidOperationException("no client");
        await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, _stop.Token);
    }

    public async Task<bool> WaitAsync(Func<bool> condition, int ms = 5000)
    {
        var until = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < until)
        {
            if (condition())
                return true;
            await Task.Delay(20);
        }
        return condition();
    }

    private async Task AcceptLoop()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var ctx = await _http.GetContextAsync();
                if (!ctx.Request.IsWebSocketRequest) { ctx.Response.StatusCode = 400; ctx.Response.Close(); continue; }
                var ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
                Interlocked.Increment(ref Connections);
                _ = Serve(ctx, ws);
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or OperationCanceledException) { }
    }

    private async Task Serve(HttpListenerContext ctx, WebSocket ws)
    {
        _current = ws;
        var buffer = new byte[8192];
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(buffer, _stop.Token);
                if (r.MessageType == WebSocketMessageType.Close)
                    break;
                var text = Encoding.UTF8.GetString(buffer, 0, r.Count);
                var msg = (JsonObject)JsonNode.Parse(text)!;
                lock (_gate)
                {
                    _texts.Add(text);
                    Received.Add(msg);
                }
                if ((string?)msg["type"] == "hello")
                {
                    if (ReplyToHello is not null)
                        await ws.SendAsync(Encoding.UTF8.GetBytes(ReplyToHello), WebSocketMessageType.Text, true, _stop.Token);
                    if (DropAfterHello || ReplyToHello?.Contains("\"error\"") == true)
                    {
                        // WebSocket.Abort alone leaves the TCP connection open with the managed HttpListener (macOS, Linux).
                        ws.Abort();
                        ctx.Response.Abort();
                        break;
                    }
                    if (SilentAfterHello)
                    {
                        await Task.Delay(Timeout.Infinite, _stop.Token);
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Close();
    }
}
