using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Meetings;
using CatToolBox.App.ViewModels.Photos;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// The settings page: the app's own settings, the post-alert, RiserBot, meeting-notes and photo organizer settings,
/// spread over tabs. The selected tab is remembered while the app runs; it is not saved.
/// </summary>
public sealed partial class SettingsPageViewModel(SettingsViewModel general, ApifySettingsViewModel alerts, RiserbotSettingsViewModel riserbot,
    MeetingSettingsViewModel meeting, PhotoSettingsViewModel photos,
    CatToolBox.App.ViewModels.Riserbot.WeatherViewModel weather) : ObservableObject
{
    public const int GeneralTab = 0;
    public const int TerminalsTab = 1;
    public const int PostAlertsTab = 2;
    public const int RiserbotTab = 3;
    public const int MeetingTab = 4;
    public const int PhotosTab = 5;
    public const int WeatherTab = 6;

    public SettingsViewModel General { get; } = general;
    public ApifySettingsViewModel Alerts { get; } = alerts;
    public RiserbotSettingsViewModel Riserbot { get; } = riserbot;
    public MeetingSettingsViewModel Meeting { get; } = meeting;
    public PhotoSettingsViewModel Photos { get; } = photos;
    public CatToolBox.App.ViewModels.Riserbot.WeatherViewModel Weather { get; } = weather;

    [ObservableProperty]
    private int _selectedTab = GeneralTab;
}
