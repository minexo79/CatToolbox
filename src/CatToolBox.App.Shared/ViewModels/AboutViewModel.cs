using System.Reflection;

namespace CatToolBox.App.ViewModels;

/// <summary>One third-party package shown on the About page.</summary>
public sealed record ThirdPartyLibrary(string Name, string Version, string Purpose, string Url);

/// <summary>
/// The About page: what the project is, who made it, and which open-source packages it uses. Static content.
/// The shared packages are listed here; each shell adds its own (UI framework, tray, hardware access).
/// </summary>
public sealed class AboutViewModel(IEnumerable<ThirdPartyLibrary> shellLibraries)
{
    public const string RepositoryUrl = "https://github.com/minexo79/CatToolbox";

    private static readonly ThirdPartyLibrary[] SharedLibraries =
    [
        new("CommunityToolkit.Mvvm", "8.4.2", "MVVM helpers and source generators", "https://www.nuget.org/packages/CommunityToolkit.Mvvm"),
        new("Microsoft.EntityFrameworkCore.Sqlite", "10.0.14", "Database (EF Core + SQLite)", "https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite"),
        new("Microsoft.Extensions.Hosting", "10.0.14", "Dependency injection and hosting", "https://www.nuget.org/packages/Microsoft.Extensions.Hosting"),
        new("Serilog", "10.0.0", "Logging (Serilog.Extensions.Hosting, Serilog.Sinks.File)", "https://www.nuget.org/packages/Serilog.Extensions.Hosting"),
    ];

    public string Version =>
        (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
         ?? "?").Split('+')[0];

    public string Repository => RepositoryUrl;

    public IReadOnlyList<ThirdPartyLibrary> Libraries { get; } =
        [.. SharedLibraries.Concat(shellLibraries).OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)];
}
