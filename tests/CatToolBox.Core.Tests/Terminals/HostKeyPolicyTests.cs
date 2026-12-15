using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class HostKeyPolicyTests
{
    [Fact]
    public void Unknown_host_asks_the_user() => Assert.Equal(HostKeyDecision.AskUser, HostKeyPolicy.Decide(null, "SHA256:abc"));

    [Fact]
    public void Same_fingerprint_is_accepted() => Assert.Equal(HostKeyDecision.Accept, HostKeyPolicy.Decide("SHA256:abc", "SHA256:abc"));

    [Fact]
    public void Different_fingerprint_is_rejected() => Assert.Equal(HostKeyDecision.Reject, HostKeyPolicy.Decide("SHA256:abc", "SHA256:xyz"));
}
