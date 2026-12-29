using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// The settings page: the app's own settings, the post-alert settings and the RiserBot settings, spread over tabs.
/// The selected tab is remembered while the app runs; it is not saved.
/// </summary>
public sealed partial class SettingsPageViewModel(SettingsViewModel general, ApifySettingsViewModel alerts, RiserbotSettingsViewModel riserbot)
    : ObservableObject
{
    public const int GeneralTab = 0;
    public const int TerminalsTab = 1;
    public const int PostAlertsTab = 2;
    public const int RiserbotTab = 3;

    public SettingsViewModel General { get; } = general;
    public ApifySettingsViewModel Alerts { get; } = alerts;
    public RiserbotSettingsViewModel Riserbot { get; } = riserbot;

    [ObservableProperty]
    private int _selectedTab = GeneralTab;
}
