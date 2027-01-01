using CatToolBox.Core.Abstractions;

namespace CatToolBox.Infrastructure;

/// <inheritdoc />
public sealed class AppPaths : IAppPaths
{
    public const string FolderName = "CatToolBox";

    public AppPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
    }

    public const string RootOverrideVariable = "CATTOOLBOX_ROOT";

    /// <summary>
    /// Uses <c>Documents\CatToolBox</c> (honours OneDrive redirection). The environment variable
    /// <c>CATTOOLBOX_ROOT</c> overrides the root; it exists only so smoke runs and tests can be isolated.
    /// </summary>
    public static AppPaths CreateDefault()
    {
        var overrideRoot = Environment.GetEnvironmentVariable(RootOverrideVariable);
        return !string.IsNullOrWhiteSpace(overrideRoot)
            ? new AppPaths(overrideRoot)
            : new AppPaths(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FolderName));
    }

    public string Root { get; }
    public string DataDirectory => Path.Combine(Root, "data");
    public string BackupDirectory => Path.Combine(DataDirectory, "backups");
    public string SecretsDirectory => Path.Combine(Root, "secrets");
    public string LogDirectory => Path.Combine(Root, "logs");
    public string ApifyDirectory => Path.Combine(Root, "apify");
    public string RiserbotDirectory => Path.Combine(Root, "riserbot");
    public string TerminalsDirectory => Path.Combine(Root, "terminals");
    public string MeetingsDirectory => Path.Combine(Root, "meetings");
    public string ModelsDirectory => Path.Combine(Root, "models");
    public string DatabasePath => Path.Combine(DataDirectory, "cattoolbox.db");
    public string SettingsPath => Path.Combine(Root, "settings.json");
    public string PhotoDatabasePath => Path.Combine(DataDirectory, "photos.db");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(BackupDirectory);
        Directory.CreateDirectory(SecretsDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(ApifyDirectory);
        Directory.CreateDirectory(RiserbotDirectory);
        Directory.CreateDirectory(TerminalsDirectory);
        Directory.CreateDirectory(MeetingsDirectory);
        Directory.CreateDirectory(ModelsDirectory);
    }
}
