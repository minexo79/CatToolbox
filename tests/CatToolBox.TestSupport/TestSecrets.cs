using System.Security.Cryptography;
using CatToolBox.Infrastructure.Secrets;

namespace CatToolBox.TestSupport;

/// <summary>
/// The protector the tests give to the secret stores: real AES-GCM with a random key per test run, the same on every OS.
/// Tests never use the platform protectors' key sources (DPAPI is per user, the macOS key lives in the login Keychain).
/// </summary>
public static class TestSecrets
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    public static ISecretProtector Protector { get; } = new AesGcmSecretProtector(() => Key);
}
