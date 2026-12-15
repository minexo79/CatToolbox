using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.App.ViewModels;

/// <summary>The settings page: the app's own settings, the post-alert settings and the RiserBot settings on one screen.</summary>
public sealed class SettingsPageViewModel(SettingsViewModel general, ApifySettingsViewModel alerts, RiserbotSettingsViewModel riserbot)
{
    public SettingsViewModel General { get; } = general;
    public ApifySettingsViewModel Alerts { get; } = alerts;
    public RiserbotSettingsViewModel Riserbot { get; } = riserbot;
}
