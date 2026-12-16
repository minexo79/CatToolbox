using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Apify;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>
/// Trusted SSH fingerprints in <c>terminals\known-hosts.json</c>, shaped <c>{"host:port": "SHA256:… SHA256:…"}</c>:
/// the fingerprints of one address are separated by spaces (devices that take turns on the same IP).
/// </summary>
public sealed class KnownHostsStore : IKnownHostsStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<KnownHostsStore> _logger;
    private readonly Dictionary<string, string> _hosts;
    private readonly bool _canWrite;

    public KnownHostsStore(IAppPaths paths, TimeProvider clock, ILogger<KnownHostsStore> logger)
    {
        _path = Path.Combine(paths.TerminalsDirectory, "known-hosts.json");
        _logger = logger;
        var loaded = JsonFile.Read<Dictionary<string, string>>(_path, clock, logger, out _canWrite);
        _hosts = new Dictionary<string, string>(loaded ?? [], StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<string> Find(string host, int port)
    {
        lock (_gate) return Split(_hosts.GetValueOrDefault(Key(host, port)));
    }

    public void Trust(string host, int port, string fingerprint)
    {
        lock (_gate)
        {
            var known = Split(_hosts.GetValueOrDefault(Key(host, port)));
            if (known.Contains(fingerprint)) return;
            _hosts[Key(host, port)] = string.Join(' ', [.. known, fingerprint]);
            if (_canWrite) JsonFile.Write(_path, _hosts, _logger);
        }
    }

    private static string Key(string host, int port) => $"{host.Trim()}:{port}";

    private static string[] Split(string? value) => value?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
}
