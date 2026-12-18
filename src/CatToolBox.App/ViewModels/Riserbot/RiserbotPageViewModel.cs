namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>The RiserBot page: one tab each for the connection state, the quick-launch list, the calendar, the weather and the firmware update.</summary>
public sealed class RiserbotPageViewModel(RiserbotViewModel status, LauncherViewModel launcher, CalendarViewModel calendar, WeatherViewModel weather, SwUpdateViewModel swUpdate)
{
    public RiserbotViewModel Status { get; } = status;
    public LauncherViewModel Launcher { get; } = launcher;
    public CalendarViewModel Calendar { get; } = calendar;
    public WeatherViewModel Weather { get; } = weather;
    public SwUpdateViewModel SwUpdate { get; } = swUpdate;
}
