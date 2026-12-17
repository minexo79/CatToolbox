using System.Runtime.Versioning;
using CatToolBox.Infrastructure;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

[Collection("EnvVar")]
public sealed class AppPathsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cattoolbox-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void EnsureCreated_creates_all_directories_under_root()
    {
        var paths = new AppPaths(_root);

        paths.EnsureCreated();

        Assert.True(Directory.Exists(paths.DataDirectory));
        Assert.True(Directory.Exists(paths.BackupDirectory));
        Assert.True(Directory.Exists(paths.SecretsDirectory));
        Assert.True(Directory.Exists(paths.LogDirectory));
    }

    [Fact]
    public void EnsureCreated_creates_the_terminals_directory()
    {
        var paths = new AppPaths(_root);

        paths.EnsureCreated();

        Assert.True(Directory.Exists(paths.TerminalsDirectory));
        Assert.StartsWith(paths.Root, paths.TerminalsDirectory);
    }

    [Fact]
    public void Paths_are_all_inside_root()
    {
        var paths = new AppPaths(_root);

        foreach (var p in new[] { paths.DatabasePath, paths.SettingsPath, paths.LogDirectory, paths.SecretsDirectory })
            Assert.StartsWith(paths.Root, p);
    }

    [Fact]
    public void EnsureCreated_is_idempotent()
    {
        var paths = new AppPaths(_root);
        paths.EnsureCreated();

        var ex = Record.Exception(paths.EnsureCreated);

        Assert.Null(ex);
    }

    [WindowsFact]
    public void CreateDefault_points_to_Documents_CatToolBox()
    {
        var paths = AppPaths.CreateDefault();

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        Assert.Equal(Path.Combine(documents, "CatToolBox"), paths.Root);
    }

    [MacFact]
    public void CreateDefault_points_to_Application_Support_on_macOS()
    {
        var paths = AppPaths.CreateDefault();

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal(Path.Combine(home, "Library", "Application Support", "CatToolBox"), paths.Root);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void EnsureCreated_makes_the_root_and_secrets_owner_only()
    {
        var paths = new AppPaths(_root);

        paths.EnsureCreated();

        const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Assert.Equal(ownerOnly, File.GetUnixFileMode(paths.Root));
        Assert.Equal(ownerOnly, File.GetUnixFileMode(paths.SecretsDirectory));
    }

    [Fact]
    public void Constructor_rejects_empty_root()
    {
        Assert.Throws<ArgumentException>(() => new AppPaths(" "));
    }
}
