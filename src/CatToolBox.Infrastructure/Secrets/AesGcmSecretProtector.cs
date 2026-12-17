using System.Security.Cryptography;

namespace CatToolBox.Infrastructure.Secrets;

/// <summary>
/// AES-256-GCM with a 32-byte key from <c>loadKey</c> (macOS: the login Keychain, see <see cref="MacKeychainKey"/>).
/// Layout: nonce (12 bytes) | tag (16) | cipher text; every call uses a fresh random nonce.
/// Whatever does not decrypt — damaged data, another key, a key that cannot be loaded (Keychain locked, access
/// denied) — is a <see cref="CryptographicException"/>, as with DPAPI, so the stores treat it as "no secret".
/// The key is loaded on first use and kept; a failed load is tried again on the next call.
/// </summary>
public sealed class AesGcmSecretProtector(Func<byte[]> loadKey) : ISecretProtector
{
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly Lock _gate = new();
    private byte[]? _key;

    public byte[] Protect(byte[] plain)
    {
        var output = new byte[NonceSize + TagSize + plain.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Key(), TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        return output;
    }

    public byte[] Unprotect(byte[] data)
    {
        if (data.Length < NonceSize + TagSize)
            throw new CryptographicException("The protected data is too short.");
        var plain = new byte[data.Length - NonceSize - TagSize];
        using var aes = new AesGcm(Key(), TagSize);
        aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain);
        return plain;
    }

    private byte[] Key()
    {
        lock (_gate)
        {
            if (_key is not null)
                return _key;
            var key = loadKey();
            if (key.Length != KeySize)
                throw new CryptographicException($"The secrets key must be {KeySize} bytes.");
            return _key = key;
        }
    }
}
