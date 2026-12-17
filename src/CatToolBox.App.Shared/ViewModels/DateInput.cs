namespace CatToolBox.App.ViewModels;

/// <summary>DatePicker gives a plain date; todos store an absolute time. A due date means "that day, local time".</summary>
public static class DateInput
{
    public static DateTimeOffset? ToLocalMidnight(DateTime? date) =>
        date is { } d ? new DateTimeOffset(d.Date, TimeZoneInfo.Local.GetUtcOffset(d.Date)) : null;
}
