using CatToolBox.Core.Terminals;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Terminals;

public sealed class TransportFactory : ITransportFactory
{
    private readonly IKnownHostsStore _knownHosts;
    private readonly IHostKeyPrompt _prompt;
    private readonly ILoggerFactory _loggers;

    public TransportFactory(IKnownHostsStore knownHosts, IHostKeyPrompt prompt, ILoggerFactory loggers)
    {
        _knownHosts = knownHosts;
        _prompt = prompt;
        _loggers = loggers;
    }

    public ITransport Create(TransportOptions options, SshCredentials? credentials) => options switch
    {
        SerialOptions o => new SerialTransport(o),
        TcpOptions o => new TcpTransport(o),
        UdpOptions o => new UdpTransport(o),
        SshOptions o => new SshTransport(o, credentials, _knownHosts, _prompt, _loggers.CreateLogger<SshTransport>()),
        _ => throw new ArgumentOutOfRangeException(nameof(options), options.Kind, "Unknown transport."),
    };
}
