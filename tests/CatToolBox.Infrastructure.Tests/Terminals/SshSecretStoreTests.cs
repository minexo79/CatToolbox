using System.Text;
using CatToolBox.Infrastructure.Terminals;
using CatToolBox.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class SshSecretStoreTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private SshSecretStore Create() => new(_root.Paths, TestSecrets.Protector, NullLogger<SshSecretStore>.Instance);

    private IEnumerable<string> SecretFiles() =>
        Directory.Exists(_root.Paths.SecretsDirectory)
            ? Directory.GetFiles(_root.Paths.SecretsDirectory, "ssh-*")
            : [];

    [Fact]
    public void Set_then_Get_returns_the_secret()
    {
        var sut = Create();
        sut.Set("pi.local", 22, "pi", "hunter2");
        Assert.Equal("hunter2", Create().Get("pi.local", 22, "pi"));
    }

    [Fact]
    public void The_file_on_disk_does_not_hold_the_plain_password()
    {
        Create().Set("pi.local", 22, "pi", "hunter2-plain");
        var file = Assert.Single(SecretFiles());
        var content = File.ReadAllText(file);
        Assert.DoesNotContain("hunter2-plain", content);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes("hunter2-plain")), content);
    }

    [Fact]
    public void Different_host_port_or_user_do_not_share_secrets()
    {
        var sut = Create();
        sut.Set("a", 22, "root", "one");
        sut.Set("b", 22, "root", "two");
        sut.Set("a", 2222, "root", "three");
        sut.Set("a", 22, "pi", "four");
        Assert.Equal("one", sut.Get("a", 22, "root"));
        Assert.Equal("two", sut.Get("b", 22, "root"));
        Assert.Equal("three", sut.Get("a", 2222, "root"));
        Assert.Equal("four", sut.Get("a", 22, "pi"));
    }

    [Fact]
    public void Remove_deletes_the_secret()
    {
        var sut = Create();
        sut.Set("a", 22, "root", "one");
        sut.Remove("a", 22, "root");
        Assert.Null(sut.Get("a", 22, "root"));
        Assert.Empty(SecretFiles());
    }

    [Fact]
    public void A_damaged_file_reads_as_null_and_is_kept()
    {
        var sut = Create();
        sut.Set("a", 22, "root", "one");
        var file = Assert.Single(SecretFiles());
        File.WriteAllText(file, "this is not base64 or dpapi !!");

        Assert.Null(sut.Get("a", 22, "root"));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Get_of_an_unknown_entry_is_null() => Assert.Null(Create().Get("nobody", 22, "none"));
}
