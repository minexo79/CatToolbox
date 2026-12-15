namespace CatToolBox.Core.Terminals;

public enum HostKeyDecision { Accept, Reject, AskUser }

/// <summary>Decides what to do with the host key an SSH server presents. A changed key is never accepted silently.</summary>
public static class HostKeyPolicy
{
    public static HostKeyDecision Decide(string? knownFingerprint, string presentedFingerprint) =>
        knownFingerprint is null
            ? HostKeyDecision.AskUser
            : string.Equals(knownFingerprint, presentedFingerprint, StringComparison.Ordinal)
                ? HostKeyDecision.Accept
                : HostKeyDecision.Reject;
}
