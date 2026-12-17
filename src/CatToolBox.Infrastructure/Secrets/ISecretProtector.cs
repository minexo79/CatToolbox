using System.Security.Cryptography;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.Infrastructure.Secrets;

/// <summary>
/// Encrypts what CatToolBox keeps under secrets\ so that only the current user on this machine can read it back.
/// Windows: DPAPI (<see cref="DpapiSecretProtector"/>). macOS: AES-GCM with a key held in the login Keychain
/// (<see cref="AesGcmSecretProtector"/> + <see cref="MacKeychainKey"/>).
/// </summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] plain);

    /// <exception cref="CryptographicException">Not protected for this user and machine, damaged, or the key is unavailable.</exception>
    byte[] Unprotect(byte[] data);
}

public static class SecretProtectors
{
    /// <summary>The login-Keychain service of the macOS app's items: the secrets key and the Outlook token cache.</summary>
    public const string KeychainService = "CatToolBox";

    public static ISecretProtector ForCurrentPlatform(IAppPaths paths)
    {
        if (OperatingSystem.IsWindows())
            return new DpapiSecretProtector();
        if (OperatingSystem.IsMacOS())
            return new AesGcmSecretProtector(MacKeychainKey.Loader(paths.SecretsDirectory));
        throw new PlatformNotSupportedException("Secrets are kept with DPAPI (Windows) or the Keychain (macOS) only.");
    }
}
