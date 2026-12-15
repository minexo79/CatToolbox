using System.Reflection;

namespace CatToolBox.App.ViewModels;

/// <summary>One third-party package shown on the About page.</summary>
public sealed record ThirdPartyLibrary(string Name, string Version, string Purpose, string Url);

/// <summary>The About page: what the project is, who made it, and which open-source packages it uses. Static content.</summary>
public sealed class AboutViewModel
{
    public const string RepositoryUrl = "https://github.com/minexo79/CatToolbox";

    public string Version =>
        (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
         ?? "?").Split('+')[0];

    public string Repository => RepositoryUrl;

    public IReadOnlyList<ThirdPartyLibrary> Libraries { get; } =
    [
        new("AdonisUI", "1.17.1", "WPF theme and window chrome", "https://www.nuget.org/packages/AdonisUI"),
        new("CommunityToolkit.Mvvm", "8.4.2", "MVVM helpers and source generators", "https://www.nuget.org/packages/CommunityToolkit.Mvvm"),
        new("FontAwesome.Sharp", "6.6.0", "Icons", "https://www.nuget.org/packages/FontAwesome.Sharp"),
        new("Hardcodet.NotifyIcon.Wpf", "2.0.1", "Tray icon", "https://www.nuget.org/packages/Hardcodet.NotifyIcon.Wpf"),
        new("LibreHardwareMonitorLib", "0.9.6", "Hardware sensors", "https://www.nuget.org/packages/LibreHardwareMonitorLib"),
        new("Microsoft.EntityFrameworkCore.Sqlite", "10.0.14", "Database (EF Core + SQLite)", "https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite"),
        new("Microsoft.Extensions.Hosting", "10.0.14", "Dependency injection and hosting", "https://www.nuget.org/packages/Microsoft.Extensions.Hosting"),
        new("NAudio.Wasapi", "2.2.1", "Audio", "https://www.nuget.org/packages/NAudio.Wasapi"),
        new("Serilog", "10.0.0", "Logging (Serilog.Extensions.Hosting, Serilog.Sinks.File)", "https://www.nuget.org/packages/Serilog.Extensions.Hosting"),
    ];
}
