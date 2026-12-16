using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using CatToolBox.Core.Abstractions;
using CatToolBox.Infrastructure.Apify;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>One file per secret in secrets\ (DPAPI, current user, Base64). A secret that cannot be decrypted reads as empty.</summary>
public sealed class DpapiSecretStore(IAppPaths paths, ILogger<DpapiSecretStore> logger) : ISecretStore
{
    public string Get(string name)
    {
        var path = Path.Combine(paths.SecretsDirectory, name);
        try
        {
            return File.Exists(path)
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(path)), null, DataProtectionScope.CurrentUser))
                : "";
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
            JsonFile.WriteText(path, Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser)), logger);
    }
}
