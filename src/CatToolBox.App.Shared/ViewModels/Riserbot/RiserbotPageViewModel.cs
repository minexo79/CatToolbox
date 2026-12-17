namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>The RiserBot page: one tab each for the connection state, the quick-launch list, the calendar and the weather.</summary>
public sealed class RiserbotPageViewModel(RiserbotViewModel status, LauncherViewModel launcher, CalendarViewModel calendar, WeatherViewModel weather)
{
    public RiserbotViewModel Status { get; } = status;
    public LauncherViewModel Launcher { get; } = launcher;
    public CalendarViewModel Calendar { get; } = calendar;
    public WeatherViewModel Weather { get; } = weather;
}
