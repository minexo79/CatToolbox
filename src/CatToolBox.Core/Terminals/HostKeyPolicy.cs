namespace CatToolBox.Core.Terminals;

public enum HostKeyDecision { Accept, AskUser, AskChanged }

/// <summary>
/// Decides what to do with the host key an SSH server presents. One address may have several trusted keys (different
/// devices taking turns on the same IP). A key that is not among them is never accepted silently: the user is asked,
/// with a warning when the address is already known under another key.
/// </summary>
public static class HostKeyPolicy
{
    public static HostKeyDecision Decide(IReadOnlyList<string> trustedFingerprints, string presentedFingerprint) =>
        trustedFingerprints.Count == 0 ? HostKeyDecision.AskUser
        : trustedFingerprints.Contains(presentedFingerprint, StringComparer.Ordinal) ? HostKeyDecision.Accept
        : HostKeyDecision.AskChanged;
}
