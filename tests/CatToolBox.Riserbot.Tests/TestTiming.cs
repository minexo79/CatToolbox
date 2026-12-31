using CatToolBox.Riserbot;

namespace CatToolBox.Riserbot.Tests;

internal static class TestTiming
{
    /// <summary>
    /// Quick retries, but a patient handshake: on a busy machine hello.ack can take over a second, and a test that is
    /// not about the timeout must not see a second connection because of it.
    /// </summary>
    public static AgentTiming Quick { get; } = new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), 5);
}
