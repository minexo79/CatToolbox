using System.Runtime.Versioning;
using System.Security.Cryptography;
using Microsoft.Identity.Client.Extensions.Msal;

namespace CatToolBox.Infrastructure.Secrets;

/// <summary>
/// The macOS secrets key: 32 random bytes kept as a generic password in the login Keychain
/// (service <see cref="SecretProtectors.KeychainService"/>, account <c>secrets-key</c>), created on first use.
/// The Keychain access is MSAL's (Microsoft.Identity.Client.Extensions.Msal), already used for the Outlook token cache;
/// it also writes an empty marker file next to the secrets.
/// A Keychain error (locked, access denied) becomes a <see cref="CryptographicException"/>.
/// </summary>
[SupportedOSPlatform("macos")]
public static class MacKeychainKey
{
    public const string Account = "secrets-key";
    private const string MarkerFile = "secrets-key.keychain";

    /// <summary>A loader for <see cref="AesGcmSecretProtector"/>: the Keychain is first touched when a secret is first read or written.</summary>
    public static Func<byte[]> Loader(string secretsDirectory) => () => LoadOrCreate(secretsDirectory);

    public static byte[] LoadOrCreate(string secretsDirectory)
    {
        try
        {
            var storage = Storage.Create(new StorageCreationPropertiesBuilder(MarkerFile, secretsDirectory)
                .WithMacKeyChain(SecretProtectors.KeychainService, Account)
                .Build());
            var key = storage.ReadData();
            if (key.Length == 32)
                return key;
            key = RandomNumberGenerator.GetBytes(32);
            storage.WriteData(key);
            return key;
        }
        // MSAL reports Keychain status codes with an internal exception type, so this boundary cannot be narrower.
        catch (Exception ex) when (ex is not CryptographicException)
        {
            throw new CryptographicException("The secrets key could not be read from or written to the Keychain.", ex);
        }
    }
}
