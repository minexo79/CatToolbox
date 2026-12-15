namespace CatToolBox.Core.Terminals;

public enum SerialParity { None, Odd, Even, Mark, Space }

public enum SerialStopBits { One, OnePointFive, Two }

public enum SerialFlow { None, XOnXOff, RtsCts }

public enum SshAuth { Password, KeyFile }

/// <summary>Connection settings for one transport. Secrets are never part of these records.</summary>
public abstract record TransportOptions(TransportKind Kind);

public sealed record SerialOptions(
    string PortName = "",
    int BaudRate = 115200,
    int DataBits = 8,
    SerialParity Parity = SerialParity.None,
    SerialStopBits StopBits = SerialStopBits.One,
    SerialFlow Flow = SerialFlow.None) : TransportOptions(TransportKind.Serial);

public sealed record TcpOptions(string Host = "", int Port = 23, int ConnectTimeoutSeconds = 10)
    : TransportOptions(TransportKind.Tcp);

public sealed record UdpOptions(int LocalPort = 0, string RemoteHost = "", int RemotePort = 0)
    : TransportOptions(TransportKind.Udp);

public sealed record SshOptions(
    string Host = "",
    int Port = 22,
    string User = "",
    SshAuth Auth = SshAuth.Password,
    string KeyFilePath = "",
    int Columns = 120,
    int Rows = 30) : TransportOptions(TransportKind.Ssh);

/// <summary>Secrets for one connection attempt. Held in memory only; stored (if at all) by <c>ISshSecretStore</c>.</summary>
public sealed record SshCredentials(string? Password, string? Passphrase);
