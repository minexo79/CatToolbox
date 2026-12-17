using System.IO.Ports;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>
/// A COM port (macOS: /dev/cu.*). Opening problems become <c>PortUnavailable</c>; a port that vanishes while open becomes <c>DeviceLost</c>.
/// Line settings the driver cannot apply on this OS (<see cref="SerialFraming"/>) fail with <c>FramingUnsupported</c> before the port is touched.
/// Parity or framing errors on the line are not a lost device and are ignored.
/// </summary>
public sealed class SerialTransport : TransportBase
{
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(1);

    private readonly SerialOptions _options;
    private SerialPort? _port;
    private CancellationTokenSource? _watch;

    public SerialTransport(SerialOptions options) => _options = options;

    public override async Task ConnectAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.PortName))
        {
            SetState(TransportState.Failed, "Terminal.Error.PortUnavailable");
            return;
        }
        if (!SerialFraming.IsSupported(_options.Parity) || !SerialFraming.IsSupported(_options.StopBits))
        {
            SetState(TransportState.Failed, "Terminal.Error.FramingUnsupported");
            return;
        }

        await DisconnectAsync().ConfigureAwait(false);
        SetState(TransportState.Connecting);

        SerialPort? port = null;
        try
        {
            port = new SerialPort(_options.PortName.Trim(), _options.BaudRate, Map(_options.Parity), _options.DataBits, Map(_options.StopBits))
            {
                Handshake = _options.Flow switch
                {
                    SerialFlow.RtsCts => Handshake.RequestToSend,
                    SerialFlow.XOnXOff => Handshake.XOnXOff,
                    _ => Handshake.None,
                },
                ReadTimeout = 500,
                WriteTimeout = 2000,
            };
            await Task.Run(port.Open, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            port?.Dispose();
            SetState(TransportState.Disconnected);
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or PlatformNotSupportedException)
        {
            port?.Dispose();
            SetState(TransportState.Failed, "Terminal.Error.PortUnavailable");
            return;
        }

        port.DataReceived += OnDataReceived;
        _port = port;
        _watch = new CancellationTokenSource();
        SetState(TransportState.Connected);
        _ = Task.Run(() => WatchAsync(port, _watch.Token));
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        var port = (SerialPort)sender;
        try
        {
            var count = port.BytesToRead;
            if (count <= 0) return;
            var buffer = new byte[count];
            var read = port.Read(buffer, 0, count);
            if (read > 0) RaiseData(buffer.AsMemory(0, read));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Lose(port);
        }
        catch (TimeoutException) { }
    }

    /// <summary>Notices an unplugged adapter even when nothing is being read or written.</summary>
    private async Task WatchAsync(SerialPort port, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(WatchInterval, ct).ConfigureAwait(false);
                var present = false;
                try { present = port.IsOpen && SerialPort.GetPortNames().Contains(_options.PortName.Trim(), StringComparer.OrdinalIgnoreCase); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }

                if (!present)
                {
                    Lose(port);
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Lose(SerialPort port)
    {
        if (!ReferenceEquals(Interlocked.CompareExchange(ref _port, null, port), port)) return;
        Release(port);
        SetState(TransportState.Failed, "Terminal.Error.DeviceLost");
    }

    public override Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        EnsureConnected();
        var port = _port ?? throw new InvalidOperationException("The transport is not connected.");
        try
        {
            port.Write(data.ToArray(), 0, data.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException)
        {
            Lose(port);
        }

        return Task.CompletedTask;
    }

    public override Task DisconnectAsync()
    {
        var port = Interlocked.Exchange(ref _port, null);
        if (port is not null) Release(port);
        SetState(TransportState.Disconnected);
        return Task.CompletedTask;
    }

    private void Release(SerialPort port)
    {
        var watch = Interlocked.Exchange(ref _watch, null);
        try { watch?.Cancel(); } catch (ObjectDisposedException) { }
        watch?.Dispose();
        port.DataReceived -= OnDataReceived;
        try { port.Dispose(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    private static Parity Map(SerialParity p) => p switch
    {
        SerialParity.Odd => Parity.Odd,
        SerialParity.Even => Parity.Even,
        SerialParity.Mark => Parity.Mark,
        SerialParity.Space => Parity.Space,
        _ => Parity.None,
    };

    private static StopBits Map(SerialStopBits s) => s switch
    {
        SerialStopBits.OnePointFive => StopBits.OnePointFive,
        SerialStopBits.Two => StopBits.Two,
        _ => StopBits.One,
    };
}
