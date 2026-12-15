using CatToolBox.App.ViewModels.Apify;

namespace CatToolBox.App.ViewModels;

/// <summary>The settings page: the app's own settings and the post-alert settings on one screen.</summary>
public sealed class SettingsPageViewModel(SettingsViewModel general, ApifySettingsViewModel alerts)
{
    public SettingsViewModel General { get; } = general;
    public ApifySettingsViewModel Alerts { get; } = alerts;
}
