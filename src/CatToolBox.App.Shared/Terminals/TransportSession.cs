using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CatToolBox.App.Services;
using CatToolBox.Core.Terminals;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace CatToolBox.App.Terminals;

/// <summary>
/// One connection plus everything the pages show about it, shared by the serial monitor and the text console.
///
/// Flow:
///   1. The transport raises events on a background thread. Those handlers only queue the bytes and add to the
///      byte counters, so a flood of packets never touches the UI.
///   2. <see cref="Flush"/> (called by a ~50 ms UI timer) drains the queue, cuts lines, and adds rows to <see cref="Rows"/>
///      (the last <see cref="MaxRows"/>) and <see cref="History"/> (everything, for saving).
///   3. State changes are posted to the UI thread; a failure keeps the rows and adds an Info row carrying the error key.
/// A connection is never re-opened by itself; the user presses Connect again.
/// </summary>
public sealed class TransportSession : ObservableObject, IAsyncDisposable
{
    private const int MaxHistory = 1_000_000;

    private readonly ITransportFactory _factory;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _clock;
    private readonly ILogger<TransportSession> _logger;
    private readonly ConcurrentQueue<Packet> _queue = new();
    private readonly LineBuffer _lines = new();
    private readonly Decoder _packetDecoder = new UTF8Encoding(false).GetDecoder();
    private readonly List<TerminalRow> _history = [];
    private ITransport? _transport;
    private TransportState _state = TransportState.Disconnected;
    private string? _errorKey;
    private long _rxBytes;
    private long _txBytes;
    private long _shownRx = -1;
    private long _shownTx = -1;
    private int _maxRows = 10_000;
    private bool _disposed;

    private sealed record Packet(DateTime Time, RowDirection Direction, byte[] Data);

    public TransportSession(ITransportFactory factory, IUiDispatcher ui, TimeProvider clock, ILogger<TransportSession> logger)
    {
        _factory = factory;
        _ui = ui;
        _clock = clock;
        _logger = logger;
    }

    public TransportState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value)) OnPropertyChanged(nameof(IsConnected));
        }
    }

    public string? ErrorKey
    {
        get => _errorKey;
        private set => SetProperty(ref _errorKey, value);
    }

    public bool IsConnected => _state == TransportState.Connected;

    public long RxBytes => Interlocked.Read(ref _rxBytes);

    public long TxBytes => Interlocked.Read(ref _txBytes);

    /// <summary>What is on screen: the newest <see cref="MaxRows"/> rows. Touch only on the UI thread.</summary>
    public ObservableCollection<TerminalRow> Rows { get; } = [];

    /// <summary>Every row since the session began, for saving (oldest dropped past one million).</summary>
    public IReadOnlyList<TerminalRow> History => _history;

    public int MaxRows
    {
        get => _maxRows;
        set
        {
            _maxRows = Math.Max(1, value);
            Trim();
        }
    }

    /// <summary>
    /// How received bytes become rows: false cuts them at line endings, true makes one row per received packet
    /// (the serial monitor, so binary data is shown as it arrived).
    /// </summary>
    public bool RowPerPacket { get; set; }

    /// <summary>Raised for each new row, in order.</summary>
    public event Action<TerminalRow>? Chunk;

    /// <summary>Raised on <see cref="Flush"/> for every received packet, as received (the text console draws from this, not from rows).</summary>
    public event Action<byte[]>? Data;

    /// <summary>Opens a new connection, closing the previous one first. Call on the UI thread.</summary>
    public async Task ConnectAsync(TransportOptions options, SshCredentials? credentials)
    {
        // No ConfigureAwait(false) here or in SendAsync: the code after the await changes bound state, so it must resume on
        // the caller's (UI) thread. Closing a TCP link, or a write that waits for socket buffer space, finishes on a pool thread.
        await DropTransportAsync();
        ErrorKey = null;

        var transport = _factory.Create(options, credentials);
        _transport = transport;
        transport.DataReceived += data => OnData(transport, data);
        transport.StateChanged += change => _ui.Post(() => OnState(transport, change));

        _logger.LogInformation("Connecting {Kind}", options.Kind);
        await transport.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
    }

    public async Task DisconnectAsync()
    {
        var transport = _transport;
        if (transport is null) return;
        await transport.DisconnectAsync().ConfigureAwait(false);
    }

    /// <summary>Tells the device the screen size changed. Does nothing while not connected.</summary>
    public Task ResizeAsync(int columns, int rows) =>
        _transport is { } transport && IsConnected ? transport.ResizeAsync(columns, rows) : Task.CompletedTask;

    /// <summary>Sends bytes and records them as a Tx row. Does nothing while not connected. Call on the UI thread.</summary>
    public async Task SendAsync(byte[] data)
    {
        var transport = _transport;
        if (transport is null || !IsConnected) return;

        try
        {
            await transport.SendAsync(data, CancellationToken.None); // resumes on the UI thread for the Flush below
        }
        catch (InvalidOperationException)
        {
            return; // the connection dropped between the check and the send; its state change tells the user
        }

        Interlocked.Add(ref _txBytes, data.Length);
        _queue.Enqueue(new Packet(_clock.GetLocalNow().DateTime, RowDirection.Tx, data));
        Flush();
    }

    /// <summary>Moves what the background thread collected into the rows. Call on the UI thread.</summary>
    public void Flush()
    {
        if (_disposed) return;

        var gotData = false;
        while (_queue.TryDequeue(out var packet))
        {
            gotData = true;
            if (packet.Direction == RowDirection.Tx)
            {
                AddRow(new TerminalRow(packet.Time, RowDirection.Tx, Encoding.UTF8.GetString(packet.Data).TrimEnd('\r', '\n'), packet.Data));
                continue;
            }

            Data?.Invoke(packet.Data);
            if (RowPerPacket)
            {
                AddRow(new TerminalRow(packet.Time, RowDirection.Rx, DecodePacket(packet.Data), packet.Data));
                continue;
            }

            foreach (var line in _lines.Append(packet.Data))
                AddRow(new TerminalRow(packet.Time, RowDirection.Rx, line.Text, line.Raw));
        }

        // A line with no ending that stayed quiet for a whole tick is a prompt: show it.
        if (!gotData && _lines.Pending.Length > 0 && _lines.Flush() is { } partial)
            AddRow(new TerminalRow(_clock.GetLocalNow().DateTime, RowDirection.Rx, partial.Text, partial.Raw, Partial: true));

        Trim();
        RaiseCountersIfChanged();
    }

    // The decoder keeps the first bytes of a character that was cut between two packets.
    private string DecodePacket(byte[] data)
    {
        var chars = new char[Encoding.UTF8.GetMaxCharCount(data.Length)];
        return new string(chars, 0, _packetDecoder.GetChars(data, 0, data.Length, chars, 0));
    }

    /// <summary>Clears the screen and the counters; <see cref="History"/> is kept.</summary>
    public void Clear()
    {
        Flush();
        Rows.Clear();
        Interlocked.Exchange(ref _rxBytes, 0);
        Interlocked.Exchange(ref _txBytes, 0);
        RaiseCountersIfChanged();
    }

    public async Task SaveAsync(string path, Func<TerminalRow, string> format) =>
        await File.WriteAllLinesAsync(path, _history.Select(format).ToList(), new UTF8Encoding(false)).ConfigureAwait(false);

    private void OnData(ITransport source, ReadOnlyMemory<byte> data)
    {
        if (_disposed || !ReferenceEquals(source, _transport) || data.IsEmpty) return;
        Interlocked.Add(ref _rxBytes, data.Length);
        _queue.Enqueue(new Packet(_clock.GetLocalNow().DateTime, RowDirection.Rx, data.ToArray()));
    }

    private void OnState(ITransport source, TransportStateChange change)
    {
        if (_disposed || !ReferenceEquals(source, _transport)) return;

        State = change.State;
        ErrorKey = change.ErrorKey;
        if (change.ErrorKey is null) return;

        Flush(); // keep the Info row after the data that arrived before the failure
        AddRow(new TerminalRow(_clock.GetLocalNow().DateTime, RowDirection.Info, change.ErrorKey, []));
        Trim();
        _logger.LogWarning("Connection ended: {ErrorKey}", change.ErrorKey);
    }

    private void AddRow(TerminalRow row)
    {
        _history.Add(row);
        Rows.Add(row);
        Chunk?.Invoke(row);
    }

    private void Trim()
    {
        while (Rows.Count > _maxRows) Rows.RemoveAt(0);
        if (_history.Count > MaxHistory) _history.RemoveRange(0, _history.Count - MaxHistory);
    }

    private void RaiseCountersIfChanged()
    {
        var rx = RxBytes;
        var tx = TxBytes;
        if (rx != _shownRx) { _shownRx = rx; OnPropertyChanged(nameof(RxBytes)); }
        if (tx != _shownTx) { _shownTx = tx; OnPropertyChanged(nameof(TxBytes)); }
    }

    private async Task DropTransportAsync()
    {
        var old = Interlocked.Exchange(ref _transport, null);
        if (old is null) return;
        try { await old.DisposeAsync().ConfigureAwait(false); }
        catch (Exception ex) { _logger.LogDebug(ex, "Closing the previous connection failed"); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        await DropTransportAsync().ConfigureAwait(false);
        _disposed = true;
    }
}
