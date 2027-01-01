namespace CatToolBox.Core.Abstractions;

/// <summary>
/// Resolves where CatToolBox stores its data, settings, secrets and logs on disk.
/// </summary>
public interface IAppPaths
{
    /// <summary>Root folder, e.g. <c>Documents\CatToolBox</c>.</summary>
    string Root { get; }

    string DataDirectory { get; }
    string BackupDirectory { get; }
    string SecretsDirectory { get; }
    string LogDirectory { get; }

    /// <summary>Settings and post history of the Apify post-alert tool.</summary>
    string ApifyDirectory { get; }

    /// <summary>The RiserBot quick-launch list.</summary>
    string RiserbotDirectory { get; }

    /// <summary>Trusted SSH host fingerprints of the text console.</summary>
    string TerminalsDirectory { get; }

    /// <summary>The Markdown meeting notes.</summary>
    string MeetingsDirectory { get; }

    /// <summary>The downloaded speech recognition models.</summary>
    string ModelsDirectory { get; }

    string DatabasePath { get; }
    string SettingsPath { get; }

    /// <summary>Database of the photo organizer: move journal and analysis cache.</summary>
    string PhotoDatabasePath { get; }

    /// <summary>Creates every directory above if it does not exist yet.</summary>
    void EnsureCreated();
}
