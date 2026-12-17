using System.Security.Cryptography;
using System.Text;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Secrets;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>
/// SSH passwords and key passphrases, one file per host+port+user in <c>secrets\ssh-&lt;id&gt;</c>
/// (encrypted by the platform's <see cref="ISecretProtector"/>, Base64). A secret that cannot be decrypted reads as null; the file is kept.
/// </summary>
public sealed class SshSecretStore : ISshSecretStore
{
    private readonly string _directory;
    private readonly ISecretProtector _protector;
    private readonly ILogger<SshSecretStore> _logger;

    public SshSecretStore(IAppPaths paths, ISecretProtector protector, ILogger<SshSecretStore> logger)
    {
        _directory = paths.SecretsDirectory;
        _protector = protector;
        _logger = logger;
    }

    public string? Get(string host, int port, string user)
    {
        try
        {
            return SecretFile.Read(_protector, PathFor(host, port, user));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("A stored SSH secret for {Host}:{Port} could not be decrypted; it has to be entered again ({Error})", host, port, ex.GetType().Name);
            return null;
        }
    }

    public void Set(string host, int port, string user, string secret) =>
        SecretFile.Write(_protector, PathFor(host, port, user), secret, _logger);

    public void Remove(string host, int port, string user)
    {
        try { File.Delete(PathFor(host, port, user)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("A stored SSH secret for {Host}:{Port} could not be removed ({Error})", host, port, ex.GetType().Name);
        }
    }

    private string PathFor(string host, int port, string user)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{host.Trim().ToLowerInvariant()}:{port}:{user}")))[..16].ToLowerInvariant();
        return Path.Combine(_directory, "ssh-" + id);
    }
}
