namespace CatToolBox.Core.Terminals;

/// <summary>Line ending appended to what the user sends.</summary>
public enum NewLineMode { None, Cr, Lf, CrLf }

public static class NewLineExtensions
{
    public static byte[] Bytes(this NewLineMode mode) => mode switch
    {
        NewLineMode.Cr => [13],
        NewLineMode.Lf => [10],
        NewLineMode.CrLf => [13, 10],
        _ => [],
    };
}

/// <summary>
/// Saved connection settings and view options of the serial monitor and the text console. Never holds secrets.
/// The text console has its own serial port and line ending (the <c>Console…</c> values); Tcp, Udp and the view options belong to the monitor, Ssh to the console.
/// </summary>
public sealed record TerminalSettings
{
    public SerialOptions Serial { get; init; } = new();
    public SerialOptions ConsoleSerial { get; init; } = new();
    public TcpOptions Tcp { get; init; } = new();
    public UdpOptions Udp { get; init; } = new();
    public SshOptions Ssh { get; init; } = new();

    public TransportKind MonitorKind { get; init; } = TransportKind.Serial;
    public TransportKind ConsoleKind { get; init; } = TransportKind.Serial;

    public bool ShowTimestamp { get; init; } = true;
    public bool AutoScroll { get; init; } = true;
    public bool HexView { get; init; }
    public NewLineMode NewLine { get; init; } = NewLineMode.CrLf;
    public NewLineMode ConsoleNewLine { get; init; } = NewLineMode.CrLf;

    /// <summary>Rows kept on screen; the saved file is not limited by this.</summary>
    public int BufferLines { get; init; } = 10_000;

    /// <summary>Text size of the rows / screen on each page.</summary>
    public int MonitorFontSize { get; init; } = 13;
    public int ConsoleFontSize { get; init; } = 13;

    /// <summary>Whether the SSH password is stored (encrypted, in the secret store). Off by default.</summary>
    public bool RememberSshPassword { get; init; }

    /// <summary>Returns a copy with every value forced into its allowed range.</summary>
    public TerminalSettings Normalize()
    {
        static SerialOptions Valid(SerialOptions? value)
        {
            var serial = value ?? new();
            return serial with
            {
                PortName = serial.PortName ?? "",
                BaudRate = Math.Max(1, serial.BaudRate),
                DataBits = Math.Clamp(serial.DataBits, 5, 8),
                Parity = Enum.IsDefined(serial.Parity) ? serial.Parity : SerialParity.None,
                StopBits = Enum.IsDefined(serial.StopBits) ? serial.StopBits : SerialStopBits.One,
                Flow = Enum.IsDefined(serial.Flow) ? serial.Flow : SerialFlow.None,
            };
        }

        var tcp = Tcp ?? new();
        var udp = Udp ?? new();
        var ssh = Ssh ?? new();
        return this with
        {
            Serial = Valid(Serial),
            ConsoleSerial = Valid(ConsoleSerial),
            Tcp = tcp with
            {
                Host = tcp.Host ?? "",
                Port = Math.Clamp(tcp.Port, 1, 65_535),
                ConnectTimeoutSeconds = Math.Clamp(tcp.ConnectTimeoutSeconds, 1, 120),
            },
            Udp = udp with
            {
                LocalPort = Math.Clamp(udp.LocalPort, 0, 65_535),
                RemoteHost = udp.RemoteHost ?? "",
                RemotePort = Math.Clamp(udp.RemotePort, 0, 65_535),
            },
            Ssh = ssh with
            {
                Host = ssh.Host ?? "",
                Port = Math.Clamp(ssh.Port, 1, 65_535),
                User = ssh.User ?? "",
                Auth = Enum.IsDefined(ssh.Auth) ? ssh.Auth : SshAuth.Password,
                KeyFilePath = ssh.KeyFilePath ?? "",
                Columns = Math.Clamp(ssh.Columns, 20, 500),
                Rows = Math.Clamp(ssh.Rows, 5, 200),
            },
            MonitorKind = Enum.IsDefined(MonitorKind) && MonitorKind != TransportKind.Ssh ? MonitorKind : TransportKind.Serial,
            ConsoleKind = ConsoleKind is TransportKind.Serial or TransportKind.Ssh ? ConsoleKind : TransportKind.Serial,   // the console talks over serial or SSH only
            NewLine = Enum.IsDefined(NewLine) ? NewLine : NewLineMode.CrLf,
            ConsoleNewLine = Enum.IsDefined(ConsoleNewLine) ? ConsoleNewLine : NewLineMode.CrLf,
            BufferLines = Math.Clamp(BufferLines, 1_000, 100_000),
            MonitorFontSize = Math.Clamp(MonitorFontSize, 8, 40),
            ConsoleFontSize = Math.Clamp(ConsoleFontSize, 8, 40),
        };
    }
}
