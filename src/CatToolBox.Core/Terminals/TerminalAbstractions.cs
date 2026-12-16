namespace CatToolBox.Core.Terminals;

/// <summary>SSH host fingerprints the user has trusted (<c>SHA256:…</c>). One address can have several.</summary>
public interface IKnownHostsStore
{
    IReadOnlyList<string> Find(string host, int port);

    void Trust(string host, int port, string fingerprint);
}

/// <summary>Encrypted storage for SSH passwords and key passphrases, one entry per host, port and user.</summary>
public interface ISshSecretStore
{
    string? Get(string host, int port, string user);

    void Set(string host, int port, string user, string secret);

    void Remove(string host, int port, string user);
}

/// <summary>Asks the user whether to trust a host key. <c>trusted</c> is empty for a host seen for the first time, otherwise the keys already trusted for that address.</summary>
public interface IHostKeyPrompt
{
    Task<bool> ConfirmAsync(string host, int port, string fingerprint, IReadOnlyList<string> trusted);
}

public interface ITransportFactory
{
    ITransport Create(TransportOptions options, SshCredentials? credentials);
}

public interface ISerialPortCatalog
{
    IReadOnlyList<string> ListPorts();
}
