using System.Runtime.Versioning;
using CatToolBox.Riserbot.Mac;

namespace CatToolBox.Riserbot.Mac.Tests;

[SupportedOSPlatform("macos")]
public class AppLauncherTests : IDisposable
{
    private readonly MacAppLauncher _launcher = new();
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "riserbot-mac-test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ExistingFileExists()
    {
        Directory.CreateDirectory(_temp);
        var file = Path.Combine(_temp, "a.txt");
        File.WriteAllText(file, "x");
        Assert.True(_launcher.Exists(file));
    }

    [Fact]
    public void AppBundleDirectoryExists()
    {
        var app = Path.Combine(_temp, "Fake.app");
        Directory.CreateDirectory(app); // an .app bundle is a directory
        Assert.True(_launcher.Exists(app));
    }

    [Fact]
    public void MissingPathDoesNotExist() =>
        Assert.False(_launcher.Exists(Path.Combine(_temp, "no-such-file-xyz")));

    [Fact]
    public void PathProgramExists() => Assert.True(_launcher.Exists("ls"));

    [Fact]
    public void UriWithRegisteredSchemeExists() => Assert.True(_launcher.Exists("https://example.com"));

    [Fact]
    public void UriWithUnknownSchemeDoesNotExist() => Assert.False(_launcher.Exists("zzznosuchscheme9://x"));

    [Fact]
    public void OpenMissingExecutableFails() => Assert.False(_launcher.Open("no-such-program-xyz", []));

    public void Dispose()
    {
        if (Directory.Exists(_temp))
            Directory.Delete(_temp, recursive: true);
    }
}
