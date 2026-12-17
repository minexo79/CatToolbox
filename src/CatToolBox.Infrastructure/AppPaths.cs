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
    /// Windows: <c>Documents\CatToolBox</c> (honours OneDrive redirection).
    /// macOS: <c>~/Library/Application Support/CatToolBox</c>; Documents there is often synced to a cloud drive and needs
    /// a privacy permission, both wrong for a database and secrets.
    /// The environment variable <c>CATTOOLBOX_ROOT</c> overrides the root; it exists only so smoke runs and tests can be isolated.
    /// </summary>
    public static AppPaths CreateDefault()
    {
        var overrideRoot = Environment.GetEnvironmentVariable(RootOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overrideRoot))
            return new AppPaths(overrideRoot);
        // On macOS .NET maps ApplicationData to ~/Library/Application Support.
        var parent = OperatingSystem.IsMacOS() ? Environment.SpecialFolder.ApplicationData : Environment.SpecialFolder.MyDocuments;
        return new AppPaths(Path.Combine(Environment.GetFolderPath(parent), FolderName));
    }

    public string Root { get; }
    public string DataDirectory => Path.Combine(Root, "data");
    public string BackupDirectory => Path.Combine(DataDirectory, "backups");
    public string SecretsDirectory => Path.Combine(Root, "secrets");
    public string LogDirectory => Path.Combine(Root, "logs");
    public string ApifyDirectory => Path.Combine(Root, "apify");
    public string RiserbotDirectory => Path.Combine(Root, "riserbot");
    public string TerminalsDirectory => Path.Combine(Root, "terminals");
    public string DatabasePath => Path.Combine(DataDirectory, "cattoolbox.db");
    public string SettingsPath => Path.Combine(Root, "settings.json");

    /// <summary>Creates the folders. On macOS / Linux the root and secrets\ are owner-only (0700); on Windows the profile's ACLs apply.</summary>
    public void EnsureCreated()
    {
        CreatePrivate(Root);
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(BackupDirectory);
        CreatePrivate(SecretsDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(ApifyDirectory);
        Directory.CreateDirectory(RiserbotDirectory);
        Directory.CreateDirectory(TerminalsDirectory);
    }

    private static void CreatePrivate(string directory)
    {
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
