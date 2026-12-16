using CatToolBox.Infrastructure.Terminals;
using CatToolBox.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class KnownHostsStoreTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private KnownHostsStore Create() => new(_root.Paths, new FakeTimeProvider(), NullLogger<KnownHostsStore>.Instance);

    private string File_ => Path.Combine(_root.Paths.TerminalsDirectory, "known-hosts.json");

    [Fact]
    public void Trust_then_Find_returns_the_fingerprint_and_survives_a_new_store()
    {
        Create().Trust("pi.local", 22, "SHA256:abc");
        Assert.Equal(new[] { "SHA256:abc" }, Create().Find("pi.local", 22));
    }

    [Fact]
    public void Find_is_per_host_and_port()
    {
        var sut = Create();
        sut.Trust("pi.local", 22, "SHA256:abc");
        Assert.Empty(sut.Find("pi.local", 2222));
        Assert.Empty(sut.Find("other", 22));
    }

    [Fact]
    public void File_format_is_host_colon_port_to_fingerprint()
    {
        Create().Trust("pi.local", 22, "SHA256:abc");
        Assert.Contains("\"pi.local:22\"", File.ReadAllText(File_));
    }

    [Fact]
    public void Devices_sharing_an_address_are_all_remembered()
    {
        var sut = Create();
        sut.Trust("192.168.1.10", 22, "SHA256:board-a");
        sut.Trust("192.168.1.10", 22, "SHA256:board-b");
        sut.Trust("192.168.1.10", 22, "SHA256:board-a");
        Assert.Equal(new[] { "SHA256:board-a", "SHA256:board-b" }, Create().Find("192.168.1.10", 22));
    }

    [Fact]
    public void Damaged_json_reads_as_unknown_and_leaves_a_corrupt_copy()
    {
        Directory.CreateDirectory(_root.Paths.TerminalsDirectory);
        File.WriteAllText(File_, "{ not json");

        Assert.Empty(Create().Find("pi.local", 22));
        Assert.Single(Directory.GetFiles(_root.Paths.TerminalsDirectory, "known-hosts.json.corrupt-*"));
    }

    [Fact]
    public void A_failed_write_does_not_throw()
    {
        Directory.CreateDirectory(_root.Paths.Root);
        File.WriteAllText(_root.Paths.TerminalsDirectory, "a file where the folder should be");
        var ex = Record.Exception(() => Create().Trust("pi.local", 22, "SHA256:abc"));
        Assert.Null(ex);
    }
}
