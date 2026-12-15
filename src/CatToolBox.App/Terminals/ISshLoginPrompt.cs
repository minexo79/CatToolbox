namespace CatToolBox.App.Terminals;

/// <summary>
/// Asks the user for the SSH password (or the key file's passphrase) for one connection attempt. The answer is used once and never kept:
/// not in settings, not on disk, not in the log. Null means the user cancelled.
/// </summary>
public interface ISshLoginPrompt
{
    Task<string?> AskAsync(string host, int port, string user, bool passphrase);
}
