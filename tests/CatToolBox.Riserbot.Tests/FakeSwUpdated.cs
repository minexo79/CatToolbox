using System.Net;
using System.Net.WebSockets;
using System.Text;

namespace CatToolBox.Riserbot.Tests;

/// <summary>
/// swupdate's web server on localhost: a websocket on /ws, and POST /upload that reads the whole body. Like the real one, it answers the
/// POST as soon as the body is read (not when the install is done) and then pushes <see cref="Script"/> on the websocket.
/// </summary>
internal sealed class FakeSwUpdated : IDisposable
{
    private readonly HttpListener _http = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource<WebSocket> _ws = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _bytes;

    public FakeSwUpdated()
    {
        using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        _http.Prefixes.Add($"http://localhost:{Port}/");
        _http.Start();
        _ = AcceptLoop();
    }

    public int Port { get; }
    /// <summary>The status of the answer to POST /upload.</summary>
    public int UploadStatus { get; set; } = 200;
    /// <summary>Sent on the websocket, in order, after the body of the upload was read and answered.</summary>
    public List<string> Script { get; } = [];
    /// <summary>Close the websocket after the script (the device reboots).</summary>
    public bool CloseAfterScript { get; set; }
    /// <summary>Wait this long after each 64 KB read, so a test can cancel in the middle of an upload.</summary>
    public int ReadDelayMs { get; set; }

    public long BytesReceived => Interlocked.Read(ref _bytes);
    /// <summary>The first 1 KB of the body: the multipart part headers.</summary>
    public string Head { get; private set; } = "";
    /// <summary>The whole body when it is up to 1 MB, as Latin-1 text; null for a bigger one.</summary>
    public string? Body { get; private set; }
    public string? Authorization { get; private set; }

    public async Task<bool> WaitAsync(Func<bool> condition, int ms = 5000)
    {
        var until = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < until)
        {
            if (condition())
                return true;
            await Task.Delay(10);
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
                _ = Task.Run(() => Handle(ctx));
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or OperationCanceledException) { }
    }

    private async Task Handle(HttpListenerContext ctx)
    {
        try
        {
            if (ctx.Request.IsWebSocketRequest && ctx.Request.Url!.AbsolutePath == "/ws")
                await ServeSocket(ctx);
            else if (ctx.Request.HttpMethod == "POST" && ctx.Request.Url!.AbsolutePath == "/upload")
                await ServeUpload(ctx);
            else
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Close();
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or WebSocketException or IOException or ObjectDisposedException or OperationCanceledException) { }
    }

    private async Task ServeSocket(HttpListenerContext ctx)
    {
        var ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
        _ws.TrySetResult(ws);
        var buffer = new byte[1024];
        while (ws.State == WebSocketState.Open)
            if ((await ws.ReceiveAsync(buffer, _stop.Token)).MessageType == WebSocketMessageType.Close)
                break;
    }

    private async Task ServeUpload(HttpListenerContext ctx)
    {
        Authorization = ctx.Request.Headers["Authorization"];
        var head = new byte[1024];
        var headLength = 0;
        var small = new MemoryStream();
        var buffer = new byte[65536];
        int n;
        while ((n = await ctx.Request.InputStream.ReadAsync(buffer, _stop.Token)) > 0)
        {
            var total = Interlocked.Add(ref _bytes, n);
            var copy = Math.Min(n, head.Length - headLength);
            Array.Copy(buffer, 0, head, headLength, copy);
            headLength += copy;
            if (total <= 1 << 20)
                small.Write(buffer, 0, n);
            if (ReadDelayMs > 0)
                await Task.Delay(ReadDelayMs, _stop.Token);
        }
        Head = Encoding.Latin1.GetString(head, 0, headLength);
        Body = small.Length == BytesReceived ? Encoding.Latin1.GetString(small.ToArray()) : null;

        var reply = Encoding.UTF8.GetBytes($"Ok, update.swu - {BytesReceived} bytes.");
        ctx.Response.StatusCode = UploadStatus;
        await ctx.Response.OutputStream.WriteAsync(reply, _stop.Token);
        ctx.Response.Close();

        var ws = await _ws.Task.WaitAsync(TimeSpan.FromSeconds(5), _stop.Token);
        foreach (var text in Script)
            await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, _stop.Token);
        if (CloseAfterScript)
            ws.Abort();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Close();
    }
}
