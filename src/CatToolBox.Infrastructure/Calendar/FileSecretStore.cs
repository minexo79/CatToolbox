using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using CatToolBox.Core.Abstractions;
using CatToolBox.Infrastructure.Secrets;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>One file per secret in secrets\, encrypted by the platform's <see cref="ISecretProtector"/>. A secret that cannot be decrypted reads as empty.</summary>
public sealed class FileSecretStore(IAppPaths paths, ISecretProtector protector, ILogger<FileSecretStore> logger) : ISecretStore
{
    public string Get(string name)
    {
        try
        {
            return SecretFile.Read(protector, Path.Combine(paths.SecretsDirectory, name)) ?? "";
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("The stored secret {Name} could not be decrypted ({Error})", name, ex.GetType().Name);
            return "";
        }
    }

    public void Set(string name, string value)
    {
        var path = Path.Combine(paths.SecretsDirectory, name);
        if (value.Length == 0)
            File.Delete(path);
        else
            SecretFile.Write(protector, path, value, logger);
    }
}
