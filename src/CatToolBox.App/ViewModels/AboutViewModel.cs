using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Updates;
using CatToolBox.Core.Updates;

namespace CatToolBox.App.ViewModels;

/// <summary>One third-party package shown on the About page.</summary>
public sealed record ThirdPartyLibrary(string Name, string Version, string Purpose, string Url);

/// <summary>
/// The About page: what the project is, who made it, which open-source packages it uses, and a button that looks for a newer release.
/// "Check for updates" asks GitHub now (it works even with the automatic check off, and does not use up the notification);
/// "Download" opens the release page in the browser.
/// </summary>
public sealed partial class AboutViewModel : ObservableObject
{
    public const string RepositoryUrl = "https://github.com/minexo79/CatToolbox";

    private readonly UpdateCheckService _check;
    private readonly IUrlOpener _urls;
    private ReleaseInfo? _release;
    private string? _stateKey;

    public AboutViewModel(UpdateCheckService check, IUrlOpener urls)
    {
        _check = check;
        _urls = urls;
        Translator.Instance.LanguageChanged += (_, _) => OnPropertyChanged(nameof(UpdateText));
    }

    public string Version => AppVersion.Current;

    public string Repository => RepositoryUrl;

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(CheckCommand))] private bool _isChecking;

    /// <summary>A newer release was found and can be opened.</summary>
    public bool CanDownload => _release is not null;

    public string UpdateText => _stateKey is null ? "" : Translator.Instance.Get(_stateKey, _release?.Version ?? "");

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task Check()
    {
        IsChecking = true;
        Show(null, null);
        try
        {
            var result = await _check.CheckAsync();
            switch (result.Status)
            {
                case UpdateStatus.Available: Show("Update.State.Available", result.Release); break;
                case UpdateStatus.UpToDate: Show("Update.State.UpToDate", null); break;
                default: Show("Update.State.Failed", null); break;
            }
        }
        finally
        {
            IsChecking = false;
        }
    }

    private bool CanCheck() => !IsChecking;

    [RelayCommand]
    private void Download() => _urls.Open(_release?.Url);

    private void Show(string? key, ReleaseInfo? release)
    {
        _stateKey = key;
        _release = release;
        OnPropertyChanged(nameof(UpdateText));
        OnPropertyChanged(nameof(CanDownload));
    }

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
        new("org.k2fsa.sherpa.onnx", "2.0.4", "Speech recognition (sherpa-onnx)", "https://www.nuget.org/packages/org.k2fsa.sherpa.onnx"),
        new("Serilog", "10.0.0", "Logging (Serilog.Extensions.Hosting, Serilog.Sinks.File)", "https://www.nuget.org/packages/Serilog.Extensions.Hosting"),
        new("SharpZipLib", "1.4.2", "Unpacking the speech model", "https://www.nuget.org/packages/SharpZipLib"),
    ];
}
