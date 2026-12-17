using System.Security.Cryptography;
using System.Text;
using CatToolBox.Infrastructure.Apify;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Secrets;

/// <summary>One secret per file under secrets\: Base64 of the protected UTF-8 text.</summary>
internal static class SecretFile
{
    /// <summary>The secret, or null when the file does not exist.</summary>
    /// <exception cref="CryptographicException">Cannot be decrypted (the caller logs and treats it as no secret).</exception>
    /// <exception cref="FormatException">Not Base64.</exception>
    public static string? Read(ISecretProtector protector, string path) =>
        File.Exists(path) ? Encoding.UTF8.GetString(protector.Unprotect(Convert.FromBase64String(File.ReadAllText(path)))) : null;

    /// <summary>Encrypts and writes (temp file, then replace). A secret that cannot be encrypted or written is logged, not thrown.</summary>
    public static bool Write(ISecretProtector protector, string path, string secret, ILogger logger)
    {
        string text;
        try
        {
            text = Convert.ToBase64String(protector.Protect(Encoding.UTF8.GetBytes(secret)));
        }
        catch (CryptographicException ex)
        {
            logger.LogWarning("{Name} could not be encrypted and was not saved ({Error})", Path.GetFileName(path), ex.Message);
            return false;
        }
        return JsonFile.WriteText(path, text, logger);
    }
}
