using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

public enum AgentState { Idle, Connecting, Online }

/// <summary>Timeouts in protocol values; tests shorten them.</summary>
public sealed record AgentTiming(
    TimeSpan HelloTimeout, TimeSpan PingInterval, TimeSpan PongTimeout, int BackoffScalePercent = 100)
{
    public static AgentTiming Default { get; } = new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));
}

/// <summary>
/// WebSocket client of riserbotd (agent.schema.json v1).
///   Open → connect → hello (≤ 5 s to hello.ack) → Online (info sent once) → status/levels/… until the link drops
///   → retry after 0.5, 1, 2, 5 s (then 5 s).
/// proto_mismatch (and bad_args / too_large before hello.ack) stop the retries: State is Idle and Error says why,
/// until the next Open. auth_failed also leaves State Idle with the error, but is retried every 5 s (the token may be fixed on the Pi). Every attempt uses a new socket; a failure of one attempt is handled once. Events come from background threads.
/// </summary>
public sealed class AgentClient : IDisposable
{
    private static readonly int[] BackoffMs = [500, 1000, 2000, 5000];
    private const int AuthRetryMs = 5000;

    private readonly AgentTiming _timing;
    private readonly string _version;
    private readonly Lock _gate = new();
    private CancellationTokenSource? _session;
    private Channel<string>? _outbox;
    private PcInfo? _info;
    private string _token = "";
    private long _connection;
    // Per connection: whether a status with cpuMHz was queued, and whether riserbotd then answered bad_args.
    private bool _clockSent, _clockRejected;
    private readonly ILogger<AgentClient>? _log;

    public AgentClient(AgentTiming? timing = null, string version = "", ILogger<AgentClient>? log = null)
    {
        _timing = timing ?? AgentTiming.Default;
        _version = version;
        _log = log;
    }

    public AgentState State { get; private set; }
    /// <summary>The protocol error code, or unreachable / timeout / closed; null when there is none.</summary>
    public string? Error { get; private set; }

    /// <summary>The riserbotd version from hello.ack; empty when it sent none or there was no handshake yet.</summary>
    public string BackendVersion { get; private set; } = "";
    /// <summary>The version of the UI on the Pi, from ui.info; empty until riserbotd sends one.</summary>
    public string FrontendVersion { get; private set; } = "";

    public event EventHandler? StateChanged;
    public event EventHandler? VersionsChanged;
    /// <summary>The code of an error message that did not end the connection (e.g. bad_args, or bad_type from an older Pi).</summary>
    public event Action<string>? ErrorReceived;
    /// <summary>Changes with every completed handshake; see <see cref="Send(JsonObject, long)"/>.</summary>
    public long Connection { get { lock (_gate) return _connection; } }
    /// <summary>Control commands (anything except the handshake and errors) received while Online.</summary>
    public event Action<JsonObject>? MessageReceived;
    /// <summary>Every text message sent (true) or received (false), with the token masked. No ping/pong.</summary>
    public event Action<bool, string>? Traffic;

    public void SetPcInfo(PcInfo info) => _info = info;

    /// <summary>Starts (or restarts) the connection. The previous one is closed first.</summary>
    public void Open(Uri url, string token)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            _session?.Cancel();
            _token = token;
            cts = _session = new CancellationTokenSource();
            Error = null;
        }
        SetState(AgentState.Connecting, null);
        _ = Task.Run(() => RunAsync(url, token, cts));
    }

    /// <summary>Closes the connection, stops retrying and clears the error.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _session?.Cancel();
            _session = null;
            _outbox = null;
        }
        BackendVersion = FrontendVersion = "";
        SetState(AgentState.Idle, null);
    }

    /// <summary>Queues a message; false (dropped) when not Online or longer than 4096 bytes.</summary>
    public bool Send(JsonObject message) => Send(message, null);

    /// <summary>Like <see cref="Send(JsonObject)"/>, but also dropped when <paramref name="connection"/> is no longer the current one.</summary>
    public bool Send(JsonObject message, long connection) => Send(message, (long?)connection);

    private bool Send(JsonObject message, long? connection)
    {
        var text = WireJson.ToWire(message);
        Channel<string>? box;
        lock (_gate)
            box = State == AgentState.Online && (connection is null || connection == _connection) ? _outbox : null;
        return box is not null && Encoding.UTF8.GetByteCount(text) <= AgentMessages.MaxBytes && box.Writer.TryWrite(text);
    }

    /// <summary>
    /// Sends a status. cpuMHz is included until riserbotd answers bad_args (an older one rejects the whole message for an
    /// unknown field); it is then left out for the rest of the connection and tried again on the next one.
    /// </summary>
    public bool SendStatus(PcSample sample)
    {
        bool withClock;
        lock (_gate)
        {
            withClock = !_clockRejected && sample.CpuMHz is not null;
            _clockSent |= withClock;
        }
        return Send(AgentMessages.Status(sample, withClock));
    }

    public void Dispose() => Close();

    private async Task RunAsync(Uri url, string token, CancellationTokenSource cts)
    {
        var attempt = 0;
        try
        {
            while (!cts.IsCancellationRequested)
            {
                var (error, stop, wasOnline) = await AttemptSafelyAsync(url, token, cts);
                if (cts.IsCancellationRequested)
                    return;
                if (stop)
                {
                    Finish(cts, AgentState.Idle, error);
                    if (error != "auth_failed")
                        return;
                    // A wrong token may be fixed on the Pi's side: stay Idle with the error shown, and try again every 5 s.
                    await Task.Delay(AuthRetryMs * _timing.BackoffScalePercent / 100, cts.Token);
                    continue;
                }
                if (wasOnline)
                    attempt = 0;
                Finish(cts, AgentState.Connecting, error);
                var delay = BackoffMs[Math.Min(attempt++, BackoffMs.Length - 1)] * _timing.BackoffScalePercent / 100;
                await Task.Delay(delay, cts.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// One attempt; an unexpected exception (for example from an event subscriber) counts as a dead link, so the retry
    /// loop goes on instead of ending with the state still Online.
    /// </summary>
    private async Task<(string Error, bool Stop, bool WasOnline)> AttemptSafelyAsync(Uri url, string token, CancellationTokenSource cts)
    {
        try
        {
            return await AttemptAsync(url, token, cts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log?.LogWarning(ex, "RiserBot link: the attempt failed unexpectedly; retrying");
            return ("closed", false, false);
        }
    }

    private async Task<(string Error, bool Stop, bool WasOnline)> AttemptAsync(Uri url, string token, CancellationTokenSource cts)
    {
        using var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = _timing.PingInterval;
        ws.Options.KeepAliveTimeout = _timing.PongTimeout;
        var online = false;
        var box = Channel.CreateUnbounded<string>();
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
        using var helloTimer = new CancellationTokenSource(_timing.HelloTimeout);
        try
        {
            using (helloTimer.Token.Register(() => attemptCts.Cancel()))
            {
                await ws.ConnectAsync(url, attemptCts.Token);
                await WriteAsync(ws, WireJson.ToWire(AgentMessages.Hello(token, _version)), attemptCts.Token);
                var buffer = new byte[8192];
                while (true)
                {
                    var text = await ReadAsync(ws, buffer, attemptCts.Token);
                    if (text is null)
                        return (online ? "closed" : "unreachable", false, online);
                    Traffic?.Invoke(false, Mask(text));
                    if (JsonNode.Parse(text) is not JsonObject msg)
                        continue;
                    switch ((string?)msg["type"])
                    {
                        case "hello.ack" when !online:
                            if ((int?)msg["proto"] != 1)
                                return ("proto_mismatch", true, false);
                            online = true;
                            BackendVersion = TextOf(msg["version"]);
                            FrontendVersion = "";
                            helloTimer.CancelAfter(Timeout.Infinite);
                            lock (_gate)
                            {
                                if (cts.IsCancellationRequested)
                                    return ("closed", false, true);
                                _outbox = box;
                                _connection++;
                                _clockSent = _clockRejected = false;
                            }
                            _ = Task.Run(() => PumpAsync(ws, box, attemptCts));
                            SetState(AgentState.Online, null);
                            if (_info is { } info)
                                Send(AgentMessages.Info(info));
                            break;
                        case "ui.info" when online:
                            FrontendVersion = TextOf(msg["version"]);
                            VersionsChanged?.Invoke(this, EventArgs.Empty);
                            break;
                        case "error":
                            var code = (string?)msg["code"] ?? "";
                            if (code is "auth_failed" or "proto_mismatch" || (!online && code is "bad_args" or "too_large"))
                                return (code, true, online);
                            if (code == "bad_args")
                                lock (_gate)
                                    _clockRejected |= _clockSent;
                            ErrorReceived?.Invoke(code);
                            break;
                        default:
                            if (online && msg["type"] is not null)
                                MessageReceived?.Invoke(msg);
                            break;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (helloTimer.IsCancellationRequested && !cts.IsCancellationRequested)
        {
            return ("timeout", false, online);
        }
        catch (OperationCanceledException) when (!cts.IsCancellationRequested)
        {
            // The send side gave up (PumpAsync cancels the attempt when a write fails). That is a dead link, not a stop:
            // report it so RunAsync retries instead of ending with the state still Online.
            return (online ? "closed" : "unreachable", false, online);
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or JsonException or HttpRequestException)
        {
            return (online ? "closed" : "unreachable", false, online);
        }
        finally
        {
            attemptCts.Cancel();
            lock (_gate)
                if (ReferenceEquals(_outbox, box))
                    _outbox = null;
            box.Writer.TryComplete();
        }
    }

    /// <summary>Sends the queued messages in order; a failure ends the attempt (the read loop sees the closed socket).</summary>
    private async Task PumpAsync(ClientWebSocket ws, Channel<string> box, CancellationTokenSource attemptCts)
    {
        try
        {
            await foreach (var text in box.Reader.ReadAllAsync(attemptCts.Token))
                await WriteAsync(ws, text, attemptCts.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or ObjectDisposedException)
        {
            // The attempt may already be over and its CTS disposed; cancelling then would throw out of this catch.
            try { attemptCts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    private async Task WriteAsync(ClientWebSocket ws, string text, CancellationToken ct)
    {
        Traffic?.Invoke(true, Mask(text));
        await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
    }

    private static async Task<string?> ReadAsync(ClientWebSocket ws, byte[] buffer, CancellationToken ct)
    {
        using var all = new MemoryStream();
        WebSocketReceiveResult r;
        do
        {
            r = await ws.ReceiveAsync(buffer, ct);
            if (r.MessageType == WebSocketMessageType.Close)
                return null;
            all.Write(buffer, 0, r.Count);
        } while (!r.EndOfMessage && all.Length < 65536);
        return Encoding.UTF8.GetString(all.ToArray());
    }

    private static string TextOf(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    private string Mask(string text) => _token.Length == 0 ? text : text.Replace(_token, "***");

    private void Finish(CancellationTokenSource cts, AgentState state, string? error)
    {
        lock (_gate)
            if (!ReferenceEquals(_session, cts))
                return;
        SetState(state, error);
    }

    private void SetState(AgentState state, string? error)
    {
        if (state != State || error != Error)
            _log?.LogInformation("RiserBot link: {Old} -> {New}{Error}", State, state, error is null ? "" : $" ({error})");
        State = state;
        Error = error;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
