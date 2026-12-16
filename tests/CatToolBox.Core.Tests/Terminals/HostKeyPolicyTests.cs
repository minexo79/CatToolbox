using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class HostKeyPolicyTests
{
    [Fact]
    public void Unknown_host_asks_the_user() => Assert.Equal(HostKeyDecision.AskUser, HostKeyPolicy.Decide([], "SHA256:abc"));

    [Fact]
    public void Same_fingerprint_is_accepted() => Assert.Equal(HostKeyDecision.Accept, HostKeyPolicy.Decide(["SHA256:abc"], "SHA256:abc"));

    [Fact]
    public void Any_of_the_trusted_fingerprints_is_accepted() =>
        Assert.Equal(HostKeyDecision.Accept, HostKeyPolicy.Decide(["SHA256:abc", "SHA256:xyz"], "SHA256:xyz"));

    [Fact]
    public void Different_fingerprint_asks_with_a_warning() => Assert.Equal(HostKeyDecision.AskChanged, HostKeyPolicy.Decide(["SHA256:abc"], "SHA256:xyz"));

    [Fact]
    public void Fingerprints_are_case_sensitive() => Assert.Equal(HostKeyDecision.AskChanged, HostKeyPolicy.Decide(["SHA256:abc"], "SHA256:ABC"));
}
