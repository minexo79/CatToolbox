using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using CatToolBox.Infrastructure.Secrets;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

public sealed class SecretProtectorTests
{
    private static AesGcmSecretProtector Aes(byte[]? key = null)
    {
        var k = key ?? RandomNumberGenerator.GetBytes(32);
        return new AesGcmSecretProtector(() => k);
    }

    [Fact]
    public void Aes_round_trips_and_never_repeats_the_cipher_text()
    {
        var sut = Aes();
        var plain = Encoding.UTF8.GetBytes("apify_api_密鑰");

        var first = sut.Protect(plain);
        var second = sut.Protect(plain);

        Assert.NotEqual(first, second);
        Assert.Equal(plain, sut.Unprotect(first));
        Assert.Equal(plain, sut.Unprotect(second));
    }

    [Fact]
    public void Aes_rejects_data_that_was_changed()
    {
        var sut = Aes();
        var data = sut.Protect([1, 2, 3]);
        data[^1] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => sut.Unprotect(data));
    }

    [Fact]
    public void Aes_rejects_data_protected_with_another_key()
    {
        var data = Aes().Protect([1, 2, 3]);

        Assert.ThrowsAny<CryptographicException>(() => Aes().Unprotect(data));
    }

    [Fact]
    public void Aes_rejects_data_shorter_than_nonce_and_tag()
    {
        Assert.ThrowsAny<CryptographicException>(() => Aes().Unprotect(new byte[27]));
    }

    [Fact]
    public void Aes_rejects_a_key_that_is_not_32_bytes()
    {
        Assert.ThrowsAny<CryptographicException>(() => Aes(new byte[16]).Protect([1]));
    }

    [Fact]
    public void A_key_that_failed_to_load_is_loaded_again_next_time()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var calls = 0;
        var sut = new AesGcmSecretProtector(() => ++calls == 1 ? throw new CryptographicException("Keychain locked") : key);

        Assert.Throws<CryptographicException>(() => sut.Protect([1]));
        var data = sut.Protect([1]);

        Assert.Equal([1], sut.Unprotect(data));
        Assert.Equal(2, calls);
    }

    [WindowsFact]
    [SupportedOSPlatform("windows")]
    public void Dpapi_round_trips_for_the_current_user()
    {
        var sut = new DpapiSecretProtector();

        Assert.Equal([7, 8, 9], sut.Unprotect(sut.Protect([7, 8, 9])));
    }
}
